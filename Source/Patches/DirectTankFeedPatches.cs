using System.Collections.Generic;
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
    private const float PreferCloserTankerMaxDistSq = 144f; // 12 tiles

    public static Pawn? FindBestDirectFeedTanker(Pawn hungryPawn, float maxDistanceSquared = float.MaxValue)
    {
        Map? map = hungryPawn?.Map;
        if (hungryPawn == null || map == null || hungryPawn.Dead || hungryPawn.Drafted || hungryPawn.needs?.food == null)
        {
            return null;
        }

        Pawn? bestTanker = null;
        float bestDistSq = maxDistanceSquared;
        IntVec3 origin = hungryPawn.Position;

        CheckPawnList(map.mapPawns.FreeColonistsSpawned, hungryPawn, origin, ref bestTanker, ref bestDistSq);
        CheckPawnList(map.mapPawns.SlavesOfColonySpawned, hungryPawn, origin, ref bestTanker, ref bestDistSq);
        CheckPawnList(map.mapPawns.PrisonersOfColonySpawned, hungryPawn, origin, ref bestTanker, ref bestDistSq);

        return bestTanker;
    }

    private static void CheckPawnList(
        List<Pawn> candidates,
        Pawn hungryPawn,
        IntVec3 origin,
        ref Pawn? bestTanker,
        ref float bestDistSq)
    {
        for (int i = 0; i < candidates.Count; i++)
        {
            Pawn tanker = candidates[i];
            if (tanker == null || tanker == hungryPawn)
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

            float distSq = (tanker.Position - origin).LengthHorizontalSquared;
            if (distSq >= bestDistSq)
            {
                continue;
            }

            if (tank.FindEdibleNutritiousSampleFor(hungryPawn, hungryPawn) == null)
            {
                continue;
            }

            if (!hungryPawn.CanReach(tanker, PathEndMode.Touch, Danger.Some))
            {
                continue;
            }

            bestDistSq = distSq;
            bestTanker = tanker;
        }
    }

    public static bool TryFindCloserTankerForFoodJob(Pawn pawn, Job? vanillaJob, out Pawn? tanker)
    {
        tanker = null;
        if (pawn == null || pawn.Drafted || pawn.Downed || pawn.InMentalState || pawn.Map == null || pawn.needs?.food == null)
        {
            return false;
        }

        if (vanillaJob == null)
        {
            tanker = FindBestDirectFeedTanker(pawn);
            return tanker != null;
        }

        if (vanillaJob.def != JobDefOf.Ingest || !vanillaJob.targetA.IsValid)
        {
            return false;
        }

        float vanillaDistSq = (vanillaJob.targetA.Cell - pawn.Position).LengthHorizontalSquared;
        float limitSq = vanillaDistSq < PreferCloserTankerMaxDistSq ? vanillaDistSq : PreferCloserTankerMaxDistSq;
        tanker = FindBestDirectFeedTanker(pawn, limitSq);
        return tanker != null;
    }

    public static bool CanTankerFeedOtherPawn(Pawn doctorOrWarden, Pawn patientOrPrisoner, bool forced)
    {
        if (doctorOrWarden == null || patientOrPrisoner == null || doctorOrWarden == patientOrPrisoner)
        {
            return false;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(doctorOrWarden);
        if (tank == null)
        {
            return false;
        }

        Need_Food? food = patientOrPrisoner.needs?.food;
        bool needsFood = food != null && (forced ? food.CurLevelPercentage < 0.99f : food.CurLevelPercentage < 0.95f);
        bool hasEdible = tank.FindEdibleNutritiousSampleFor(patientOrPrisoner, doctorOrWarden) != null;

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
/// Lets hungry pawns feed directly from nearby non-drafted compatible tanker pawns (faster than normal eating)
/// when no closer loose food is available, or as a fallback when map food is absent.
/// </summary>
[HarmonyPatch(typeof(JobGiver_GetFood), "TryGiveJob", typeof(Pawn))]
public static class Patch_JobGiver_GetFood_DirectTankFeed
{
    public static void Postfix(Pawn pawn, ref Job? __result, bool __runOriginal)
    {
        if (!__runOriginal || pawn == null || pawn.Dead || pawn.Drafted || pawn.Downed || pawn.Map == null)
        {
            return;
        }

        if (!pawn.RaceProps.Humanlike
            || !pawn.RaceProps.EatsFood
            || pawn.needs?.food == null
            || pawn.Deathresting
            || pawn.health?.capacities?.CapableOf(PawnCapacityDefOf.Manipulation) != true)
        {
            return;
        }

        if (__result == null && pawn.needs.food.CurCategory < HungerCategory.Hungry)
        {
            return;
        }

        if (DirectTankFeedHelper.TryFindCloserTankerForFoodJob(pawn, __result, out Pawn? tanker) && tanker != null)
        {
            __result = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_FeedFromTanker, tanker);
        }
    }
}

/// <summary>
/// Lets tanker doctors directly feed hungry patients from their own tank via pressurized hose.
/// </summary>
[HarmonyPatch(typeof(WorkGiver_FeedPatient), nameof(WorkGiver_FeedPatient.HasJobOnThing), typeof(Pawn), typeof(Thing), typeof(bool))]
public static class Patch_WorkGiver_FeedPatient_HasJob_TankDirect
{
    public static void Postfix(Pawn pawn, Thing t, bool forced, ref bool __result, bool __runOriginal)
    {
        if (!__runOriginal || __result || pawn == null || t is not Pawn patient || !FeedPatientUtility.ShouldBeFed(patient))
        {
            return;
        }

        if (DirectTankFeedHelper.CanTankerFeedOtherPawn(pawn, patient, forced))
        {
            __result = true;
        }
    }
}

[HarmonyPatch(typeof(WorkGiver_FeedPatient), nameof(WorkGiver_FeedPatient.JobOnThing), typeof(Pawn), typeof(Thing), typeof(bool))]
public static class Patch_WorkGiver_FeedPatient_JobOnThing_TankDirect
{
    public static bool Prefix(Pawn pawn, Thing t, bool forced, ref Job? __result)
    {
        if (pawn == null || t is not Pawn patient || !FeedPatientUtility.ShouldBeFed(patient))
        {
            return true;
        }

        if (!DirectTankFeedHelper.CanTankerFeedOtherPawn(pawn, patient, forced))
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
    public static bool Prefix(Pawn pawn, Thing t, bool forced, ref Job? __result)
    {
        if (pawn == null || t is not Pawn prisoner || !prisoner.IsPrisonerOfColony || !WardenFeedUtility.ShouldBeFed(prisoner))
        {
            return true;
        }

        if (!DirectTankFeedHelper.CanTankerFeedOtherPawn(pawn, prisoner, forced))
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

    protected override FloatMenuOption? GetSingleOptionFor(Pawn clickedPawn, FloatMenuContext context)
    {
        Pawn? actor = context?.FirstSelectedPawn;
        if (actor == null || clickedPawn == null || actor == clickedPawn || actor.needs?.food == null || !actor.RaceProps.EatsFood)
        {
            return null;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(clickedPawn);
        if (tank == null || tank.StoredLiters <= 0f)
        {
            return null;
        }

        Thing? sample = tank.FindEdibleNutritiousSampleFor(actor, actor);
        if (sample == null)
        {
            return null;
        }

        string label = $"Feed directly from {clickedPawn.LabelShort} ({sample.def.LabelCap})";

        if (clickedPawn.Drafted)
        {
            return new FloatMenuOption($"{label}: drafted", null);
        }

        if (!DirectTankFeedRules.CanUseTankerForExternalDirectAccess(
                samePawn: false,
                tankerSpawned: clickedPawn.Spawned,
                tankerDead: clickedPawn.Dead,
                tankerDrafted: false,
                tankerHostileToActor: clickedPawn.HostileTo(actor),
                tankerInAggroMentalState: clickedPawn.InAggroMentalState,
                tankerPrisonBreaking: PrisonBreakUtility.IsPrisonBreaking(clickedPawn),
                tankerActivelyMoving: false,
                hasTank: true))
        {
            return null;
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
