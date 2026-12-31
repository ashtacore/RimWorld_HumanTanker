using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Integrations;
using HumanTanker.Jobs;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Patches;

internal static class DirectTankFeedHelper
{
    private const float PreferTankerMaxDistSq = 225f; // 15 tiles when comparing against vanilla food
    private static readonly List<Pawn> MapTankersScratch = new(8);

    public static bool IsColonyFoodConsumer(Pawn? pawn)
    {
        return pawn != null && (pawn.IsColonist || pawn.IsSlaveOfColony || pawn.IsPrisonerOfColony);
    }

    public static Pawn? FindBestDirectFeedTanker(
        Pawn hungryPawn,
        bool careIfNotAcceptableForTitle,
        out ThingDef? selectedFoodDef,
        float minOptimality = float.NegativeInfinity,
        float maxDistanceSquared = float.MaxValue)
    {
        selectedFoodDef = null;
        Map? map = hungryPawn?.Map;
        if (hungryPawn == null || map == null || hungryPawn.Dead || hungryPawn.Drafted || hungryPawn.needs?.food == null || !TankUtility.HasAnyTankOnMap(map))
        {
            return null;
        }

        Pawn? bestTanker = null;
        float bestOptimality = minOptimality;
        IntVec3 origin = hungryPawn.Position;

        TankUtility.FillMapTankers(map, MapTankersScratch);
        try
        {
            CheckPawnList(MapTankersScratch, hungryPawn, origin, careIfNotAcceptableForTitle, maxDistanceSquared, ref bestTanker, ref selectedFoodDef, ref bestOptimality);
        }
        finally
        {
            MapTankersScratch.Clear();
        }

        return bestTanker;
    }

    private static void CheckPawnList(
        List<Pawn> candidates,
        Pawn hungryPawn,
        IntVec3 origin,
        bool careIfNotAcceptableForTitle,
        float maxDistanceSquared,
        ref Pawn? bestTanker,
        ref ThingDef? selectedFoodDef,
        ref float bestOptimality)
    {
        for (int i = 0; i < candidates.Count; i++)
        {
            Pawn tanker = candidates[i];
            if (tanker == null
                || tanker == hungryPawn
                || (!tanker.IsColonist && !tanker.IsSlaveOfColony && !tanker.IsPrisonerOfColony))
            {
                continue;
            }

            float distSq = (tanker.Position - origin).LengthHorizontalSquared;
            if (distSq > maxDistanceSquared)
            {
                continue;
            }

            Hediff_HumanTank? tank = TankUtility.TryGetTank(tanker);
            if (!DirectTankFeedRules.CanUseTankerForExternalDirectAccess(
                    samePawn: false,
                    tankerSpawned: tanker.Spawned,
                    tankerDead: tanker.Dead,
                    tankerDrafted: tanker.Drafted,
                    tankerHostileToActor: tanker.HostileTo(hungryPawn),
                    tankerInAggroMentalState: tanker.InAggroMentalState,
                    tankerPrisonBreaking: PrisonBreakUtility.IsPrisonBreaking(tanker),
                    tankerActivelyMoving: tanker.pather != null && tanker.pather.MovingNow,
                    hasTank: tank != null))
            {
                continue;
            }

            bool forbidden = tanker.IsForbidden(hungryPawn)
                || (hungryPawn.IsPrisonerOfColony
                    && (tanker.IsForbidden(Faction.OfPlayer) || !PrisonExpandedBridge.IsCellAllowedForPrisoner(hungryPawn, tanker.Position)));
            if (forbidden || tank == null || !tank.CanAcceptExternalFeeder(hungryPawn))
            {
                continue;
            }

            Thing? sample = tank.FindEdibleNutritiousSampleFor(hungryPawn, hungryPawn, careIfNotAcceptableForTitle);
            if (sample == null)
            {
                continue;
            }

            float dist = MathF.Sqrt(distSq);
            float rawOptimality = FoodUtility.FoodOptimality(hungryPawn, sample, sample.def, dist, takingToInventory: false);
            if (!float.IsFinite(rawOptimality))
            {
                continue;
            }

            float optimality = rawOptimality + DirectTankFeedRules.PressurizedFeedOptimalityBonus;
            if (optimality <= bestOptimality)
            {
                continue;
            }

            if (!hungryPawn.CanReach(tanker, PathEndMode.Touch, Danger.Some))
            {
                continue;
            }

            bestOptimality = optimality;
            bestTanker = tanker;
            selectedFoodDef = sample.def;
        }
    }

    public static bool TryFindBetterTankerForFoodJob(Pawn pawn, Job? vanillaJob, bool careIfNotAcceptableForTitle, out Pawn? tanker, out ThingDef? selectedFoodDef)
    {
        tanker = null;
        selectedFoodDef = null;
        if (pawn == null || pawn.Drafted || pawn.Downed || pawn.InMentalState || pawn.Map == null || pawn.needs?.food == null)
        {
            return false;
        }

        if (vanillaJob == null)
        {
            tanker = FindBestDirectFeedTanker(pawn, careIfNotAcceptableForTitle, out selectedFoodDef);
            return tanker != null;
        }

        if (vanillaJob.def != JobDefOf.Ingest || !vanillaJob.targetA.HasThing || vanillaJob.targetA.Thing is not Thing vanillaFood || !vanillaFood.Spawned)
        {
            return false;
        }

        ThingDef? vanillaFoodDef = FoodUtility.GetFinalIngestibleDef(vanillaFood, harvest: false);
        if (vanillaFoodDef?.ingestible == null)
        {
            return false;
        }

        float vanillaDist = (vanillaFood.Position - pawn.Position).LengthHorizontal;
        float vanillaOptimality = FoodUtility.FoodOptimality(pawn, vanillaFood, vanillaFoodDef, vanillaDist, takingToInventory: false);
        if (!float.IsFinite(vanillaOptimality))
        {
            return false;
        }

        tanker = FindBestDirectFeedTanker(
            pawn,
            careIfNotAcceptableForTitle,
            out selectedFoodDef,
            minOptimality: vanillaOptimality,
            maxDistanceSquared: PreferTankerMaxDistSq);
        return tanker != null;
    }

    public static bool PassesFeedPatientVanillaGuards(WorkGiver_FeedPatient workGiver, Pawn doctor, Pawn patient)
    {
        if (workGiver.def.feedHumanlikesOnly && !patient.RaceProps.Humanlike)
        {
            return false;
        }

        if (workGiver.def.feedAnimalsOnly && !patient.IsAnimal)
        {
            return false;
        }

        if (patient.DevelopmentalStage.Baby())
        {
            return false;
        }

        if (!FeedPatientUtility.IsHungry(patient) || !FeedPatientUtility.ShouldBeFed(patient))
        {
            return false;
        }

        if (WardenFeedUtility.ShouldBeFed(patient) && !doctor.IsColonyMech)
        {
            return false;
        }

        if (patient.foodRestriction != null
            && patient.foodRestriction.GetCurrentRespectedRestriction(doctor)?.filter.AllowedDefCount == 0)
        {
            return false;
        }

        return true;
    }

    public static bool CanTankerFeedOtherPawn(Pawn doctorOrWarden, Pawn patientOrPrisoner, bool forced, bool requireHungry)
    {
        if (doctorOrWarden == null || patientOrPrisoner == null || doctorOrWarden == patientOrPrisoner)
        {
            return false;
        }

        if (!forced && patientOrPrisoner.IsForbidden(doctorOrWarden))
        {
            return false;
        }

        if (patientOrPrisoner.InAggroMentalState || PrisonBreakUtility.IsPrisonBreaking(patientOrPrisoner))
        {
            return false;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(doctorOrWarden);
        if (tank == null)
        {
            return false;
        }

        Need_Food? food = patientOrPrisoner.needs?.food;
        bool needsFood = food != null && (requireHungry
            ? FeedPatientUtility.IsHungry(patientOrPrisoner)
            : (forced ? food.CurLevelPercentage < 0.99f : food.CurLevelPercentage < 0.95f));
        bool careTitle = !forced && food != null && food.CurCategory < HungerCategory.Starving;
        bool hasEdible = tank.FindEdibleNutritiousSampleFor(patientOrPrisoner, doctorOrWarden, careTitle) != null;

        if (!DirectTankFeedRules.CanDirectFeedTargetFromTank(
                samePawn: false,
                actorHasTank: true,
                targetSpawned: patientOrPrisoner.Spawned,
                targetDead: patientOrPrisoner.Dead,
                targetDrafted: patientOrPrisoner.Drafted,
                targetHostileToActor: patientOrPrisoner.HostileTo(doctorOrWarden),
                targetNeedsFood: needsFood,
                tankHasEdibleFoodForTarget: hasEdible))
        {
            return false;
        }

        return doctorOrWarden.CanReserveAndReach(patientOrPrisoner, PathEndMode.Touch, Danger.Some, ignoreOtherReservations: forced);
    }
}

/// <summary>
/// Non-destructively pauses a tanker pawn's path follower while external feeders are actively plugged into
/// their tank, preserving curPath/moving so Toils_Goto resumes cleanly after the brief pressurized feed.
/// Never interferes with drafted, downed, mental-state, emergency, or player-forced jobs.
/// </summary>
[HarmonyPatch(typeof(Pawn_PathFollower), nameof(Pawn_PathFollower.PatherTick))]
public static class Patch_Pawn_PathFollower_HoldStationaryDuringTankFeed
{
    private static readonly AccessTools.FieldRef<Pawn_PathFollower, Pawn>? PawnFieldRef =
        AccessTools.FieldRefAccess<Pawn_PathFollower, Pawn>("pawn");

    public static bool Prefix(Pawn_PathFollower __instance)
    {
        if (!Hediff_HumanTank.HasAnyEngagedExternalFeeders || PawnFieldRef == null)
        {
            return true;
        }

        Pawn? pawn = PawnFieldRef(__instance);
        if (pawn == null || !Hediff_HumanTank.IsTankerPawnEngaged(pawn.thingIDNumber))
        {
            return true;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null || tank.EngagedExternalFeederCount <= 0)
        {
            Hediff_HumanTank.ClearTankerEngaged(pawn.thingIDNumber);
            return true;
        }

        bool hold = DirectTankFeedRules.ShouldHoldTankerStationary(
            activeExternalFeederCount: tank.EngagedExternalFeederCount,
            tankerDead: pawn.Dead,
            tankerDrafted: pawn.Drafted,
            tankerDowned: pawn.Downed,
            tankerInMentalState: pawn.InMentalState,
            tankerInEmergencyJob: JobDriver_FeedFromTanker.IsEmergencyJob(pawn.CurJobDef),
            tankerInPlayerForcedJob: pawn.CurJob?.playerForced == true);

        return !hold;
    }
}

/// <summary>
/// Keeps an idle standard (non-Multi-Feeder) tanker briefly waiting when an external feeder is already
/// plugged into their tank, preventing non-emergency ThinkTree work from aborting the active drink mid-feed
/// while still allowing drafted, player-forced, mental-state, and emergency jobs immediately.
/// </summary>
[HarmonyPatch(typeof(Pawn_JobTracker), "DetermineNextJob")]
public static class Patch_Pawn_JobTracker_DeferWorkDuringStandardTankFeed
{
    private static readonly AccessTools.FieldRef<Pawn_JobTracker, Pawn>? PawnFieldRef =
        AccessTools.FieldRefAccess<Pawn_JobTracker, Pawn>("pawn");

    public static void Postfix(Pawn_JobTracker __instance, ref ThinkResult __result)
    {
        if (!Hediff_HumanTank.HasAnyEngagedExternalFeeders || PawnFieldRef == null || __result.Job == null)
        {
            return;
        }

        Pawn? pawn = PawnFieldRef(__instance);
        if (pawn == null || !Hediff_HumanTank.IsTankerPawnEngaged(pawn.thingIDNumber))
        {
            return;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null || tank.EngagedExternalFeederCount <= 0)
        {
            Hediff_HumanTank.ClearTankerEngaged(pawn.thingIDNumber);
            return;
        }

        Job nextJob = __result.Job;
        JobDef? nextDef = nextJob.def;
        bool isIdleWait = nextDef == JobDefOf.Wait
            || nextDef == JobDefOf.Wait_Wander
            || nextDef == JobDefOf.Wait_MaintainPosture
            || nextDef == JobDefOf.LayDown;

        if (!DirectTankFeedRules.ShouldDeferNewJobForActiveStandardFeeder(
                hasMultiFeeder: tank.HasMultiFeeder,
                engagedExternalFeederCount: tank.EngagedExternalFeederCount,
                tankerDead: pawn.Dead,
                tankerDrafted: pawn.Drafted,
                tankerDowned: pawn.Downed,
                tankerInMentalState: pawn.InMentalState,
                nextJobIsEmergency: JobDriver_FeedFromTanker.IsEmergencyJob(nextDef),
                nextJobIsPlayerForced: nextJob.playerForced || __result.FromQueue,
                nextJobIsIdleWait: isIdleWait))
        {
            return;
        }

        Job briefWait = JobMaker.MakeJob(JobDefOf.Wait);
        briefWait.expiryInterval = 30;
        __result = new ThinkResult(briefWait, __result.SourceNode, __result.Tag, fromQueue: false);
    }
}

/// <summary>
/// Lets hungry colony pawns feed directly from nearby non-drafted compatible tanker pawns (faster than normal eating)
/// when FoodOptimality favors the pressurized tanker over loose food, or as a fallback when map food is absent.
/// </summary>
[HarmonyPatch(typeof(JobGiver_GetFood), "TryGiveJob", typeof(Pawn))]
public static class Patch_JobGiver_GetFood_DirectTankFeed
{
    private static readonly AccessTools.FieldRef<JobGiver_GetFood, HungerCategory>? MinCategoryRef =
        AccessTools.FieldRefAccess<JobGiver_GetFood, HungerCategory>("minCategory");

    private static readonly AccessTools.FieldRef<JobGiver_GetFood, float>? MaxLevelPercentageRef =
        AccessTools.FieldRefAccess<JobGiver_GetFood, float>("maxLevelPercentage");

    public static void Postfix(JobGiver_GetFood __instance, Pawn pawn, ref Job? __result, bool __runOriginal)
    {
        if (!__runOriginal || pawn == null || pawn.Dead || pawn.Drafted || pawn.Downed || pawn.Map == null || !TankUtility.HasAnyTankOnMap(pawn.Map))
        {
            return;
        }

        if (!DirectTankFeedHelper.IsColonyFoodConsumer(pawn)
            || !pawn.RaceProps.Humanlike
            || !pawn.RaceProps.EatsFood
            || pawn.needs?.food == null
            || pawn.Deathresting
            || pawn.health?.capacities?.CapableOf(PawnCapacityDefOf.Manipulation) != true)
        {
            return;
        }

        Need_Food food = pawn.needs.food;
        HungerCategory minCategory = MinCategoryRef != null ? MinCategoryRef(__instance) : HungerCategory.Hungry;
        float maxLevelPct = MaxLevelPercentageRef != null ? MaxLevelPercentageRef(__instance) : 1f;
        if (food.CurCategory < minCategory || food.CurLevelPercentage > maxLevelPct)
        {
            return;
        }

        if (food.CurCategory < HungerCategory.Starving && FoodUtility.ShouldBeFedBySomeone(pawn))
        {
            return;
        }

        bool careTitle = food.CurCategory < HungerCategory.Starving;
        if (DirectTankFeedHelper.TryFindBetterTankerForFoodJob(pawn, __result, careTitle, out Pawn? tanker, out ThingDef? selectedFoodDef) && tanker != null)
        {
            Job feedJob = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_FeedFromTanker, tanker);
            feedJob.thingDefToCarry = selectedFoodDef;
            __result = feedJob;
        }
    }
}

/// <summary>
/// Lets tanker doctors directly feed hungry patients from their own tank via pressurized hose.
/// </summary>
[HarmonyPatch(typeof(WorkGiver_FeedPatient), nameof(WorkGiver_FeedPatient.HasJobOnThing), typeof(Pawn), typeof(Thing), typeof(bool))]
public static class Patch_WorkGiver_FeedPatient_HasJob_TankDirect
{
    public static void Postfix(WorkGiver_FeedPatient __instance, Pawn pawn, Thing t, bool forced, ref bool __result, bool __runOriginal)
    {
        if (!__runOriginal || __result || pawn == null || t is not Pawn patient)
        {
            return;
        }

        if (!DirectTankFeedHelper.PassesFeedPatientVanillaGuards(__instance, pawn, patient))
        {
            return;
        }

        if (DirectTankFeedHelper.CanTankerFeedOtherPawn(pawn, patient, forced, requireHungry: true))
        {
            JobFailReason.Clear();
            __result = true;
        }
    }
}

[HarmonyPatch(typeof(WorkGiver_FeedPatient), nameof(WorkGiver_FeedPatient.JobOnThing), typeof(Pawn), typeof(Thing), typeof(bool))]
public static class Patch_WorkGiver_FeedPatient_JobOnThing_TankDirect
{
    public static bool Prefix(WorkGiver_FeedPatient __instance, Pawn pawn, Thing t, bool forced, ref Job? __result)
    {
        if (pawn == null || t is not Pawn patient)
        {
            return true;
        }

        if (!DirectTankFeedHelper.PassesFeedPatientVanillaGuards(__instance, pawn, patient))
        {
            return true;
        }

        if (!DirectTankFeedHelper.CanTankerFeedOtherPawn(pawn, patient, forced, requireHungry: true))
        {
            return true;
        }

        __result = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_FeedOtherFromTank, patient);
        return false;
    }
}

/// <summary>
/// Lets tanker wardens directly feed hungry prisoners from their own tank via pressurized hose.
/// </summary>
[HarmonyPatch(typeof(WorkGiver_Warden_Feed), nameof(WorkGiver_Warden_Feed.JobOnThing), typeof(Pawn), typeof(Thing), typeof(bool))]
public static class Patch_WorkGiver_Warden_Feed_JobOnThing_TankDirect
{
    private static readonly Func<WorkGiver_Warden, Pawn, Thing, bool, bool>? ShouldTakeCareOfPrisonerDelegate =
        CreateShouldTakeCareDelegate();

    private static Func<WorkGiver_Warden, Pawn, Thing, bool, bool>? CreateShouldTakeCareDelegate()
    {
        MethodInfo? method = AccessTools.Method(
            typeof(WorkGiver_Warden),
            "ShouldTakeCareOfPrisoner",
            new[] { typeof(Pawn), typeof(Thing), typeof(bool) });
        return method != null
            ? AccessTools.MethodDelegate<Func<WorkGiver_Warden, Pawn, Thing, bool, bool>>(method)
            : null;
    }

    public static bool Prefix(WorkGiver_Warden_Feed __instance, Pawn pawn, Thing t, bool forced, ref Job? __result)
    {
        if (pawn == null || t is not Pawn prisoner || !prisoner.IsPrisonerOfColony)
        {
            return true;
        }

        if (ShouldTakeCareOfPrisonerDelegate == null || !ShouldTakeCareOfPrisonerDelegate(__instance, pawn, prisoner, false))
        {
            return true;
        }

        if (!WardenFeedUtility.ShouldBeFed(prisoner))
        {
            return true;
        }

        Need_Food? food = prisoner.needs?.food;
        if (food == null || food.CurLevelPercentage >= food.PercentageThreshHungry + 0.02f)
        {
            return true;
        }

        if (prisoner.foodRestriction != null
            && prisoner.foodRestriction.GetCurrentRespectedRestriction(pawn)?.filter.AllowedDefCount == 0)
        {
            return true;
        }

        if (!DirectTankFeedHelper.CanTankerFeedOtherPawn(pawn, prisoner, forced, requireHungry: true))
        {
            return true;
        }

        __result = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_FeedOtherFromTank, prisoner);
        return false;
    }
}

/// <summary>
/// RimWorld 1.7 FloatMenuOptionProvider adding a right-click "Feed directly from {tanker}" option
/// for undrafted colonists targeting a non-drafted compatible tanker pawn.
/// </summary>
public sealed class FloatMenuOptionProvider_FeedFromTanker : FloatMenuOptionProvider
{
    protected override bool Drafted => false;
    protected override bool Undrafted => true;
    protected override bool Multiselect => false;
    protected override bool CanSelfTarget => false;
    protected override bool RequiresManipulation => true;

    protected override FloatMenuOption? GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
    {
        Pawn? actor = context?.FirstSelectedPawn;
        if (actor == null || clickedPawn == null || actor == clickedPawn || actor.needs?.food == null || !actor.RaceProps.EatsFood)
        {
            return null;
        }

        if (!clickedPawn.Spawned
            || clickedPawn.Dead
            || clickedPawn.HostileTo(actor)
            || clickedPawn.InAggroMentalState
            || PrisonBreakUtility.IsPrisonBreaking(clickedPawn))
        {
            return null;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(clickedPawn);
        if (tank == null || tank.StoredLiters <= 0f)
        {
            return null;
        }

        Thing? sample = tank.FindEdibleNutritiousSampleFor(actor, actor, careIfNotAcceptableForTitle: false);
        if (sample == null)
        {
            return null;
        }

        string label = $"Feed directly from {clickedPawn.LabelShort} ({sample.def.LabelCap})";
        if (FoodUtility.MoodFromIngesting(actor, sample, sample.def) < 0f)
        {
            label += $" ({"WarningFoodDisliked".Translate()})";
        }

        if (clickedPawn.Drafted)
        {
            return new FloatMenuOption($"{label}: drafted", null);
        }

        if (actor.needs.food.NutritionWanted <= 0.01f)
        {
            return new FloatMenuOption($"{label}: already full", null);
        }

        if (!tank.CanAcceptExternalFeeder(actor))
        {
            return new FloatMenuOption($"{label}: all feeder ports occupied", null);
        }

        if (!actor.CanReach(clickedPawn, PathEndMode.Touch, Danger.Deadly))
        {
            return new FloatMenuOption($"{label}: no path", null);
        }

        return FloatMenuUtility.DecoratePrioritizedTask(
            new FloatMenuOption(label, () =>
            {
                Job job = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_FeedFromTanker, clickedPawn);
                job.thingDefToCarry = sample.def;
                actor.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }),
            actor,
            clickedPawn);
    }
}
