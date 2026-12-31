using System;
using System.Collections.Generic;
using HarmonyLib;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Storage;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Patches;

public readonly struct BillScanContext
{
    public readonly WorkGiver_DoBill? Scanner;
    public readonly Pawn? Pawn;
    public readonly Thing? Bench;
    public readonly bool Forced;

    public BillScanContext(WorkGiver_DoBill? scanner, Pawn? pawn, Thing? bench, bool forced)
    {
        Scanner = scanner;
        Pawn = pawn;
        Bench = bench;
        Forced = forced;
    }
}

internal static class TankerWorkAffinity
{
    private static readonly TankerDeferralTracker Tracker = new();
    private static readonly List<Pawn> MapTankersScratch = new(8);
    private static Game? _lastGame;

    [ThreadStatic]
    private static BillScanContext _activeBillScan;

    public static BillScanContext ActiveBillScan => _activeBillScan;

    public static BillScanContext PushBillScan(WorkGiver_DoBill? scanner, Pawn? pawn, Thing? bench, bool forced)
    {
        BillScanContext prev = _activeBillScan;
        bool effectiveForced = forced || (pawn != null && FloatMenuMakerMap.makingFor == pawn);
        _activeBillScan = new BillScanContext(scanner, pawn, bench, effectiveForced);
        return prev;
    }

    public static void PopBillScan(BillScanContext previous)
    {
        _activeBillScan = previous;
    }

    public static bool ShouldDeferNonTanker(
        Pawn candidate,
        Thing target,
        WorkGiver? workGiver,
        WorkTypeDef? workType,
        bool forced,
        bool candidateIsMatchedTanker,
        Func<Pawn, Hediff_HumanTank, bool> tankerMatches)
    {
        if (forced || candidateIsMatchedTanker || candidate == null || target == null || workType == null || candidate.Map == null)
        {
            return false;
        }

        if (!TankUtility.HasAnyTankOnMap(candidate.Map))
        {
            return false;
        }

        if (candidate.workSettings is not { EverWork: true })
        {
            return false;
        }

        if (!ReferenceEquals(_lastGame, Current.Game))
        {
            _lastGame = Current.Game;
            Tracker.Clear();
        }

        Map map = candidate.Map;
        int currentTick = Find.TickManager?.TicksGame ?? 0;
        int targetKey = target.thingIDNumber;
        if (Tracker.IsInStarvationGraceWindow(map.uniqueID, targetKey, currentTick))
        {
            return false;
        }

        int candidatePriority = candidate.workSettings.GetPriority(workType);
        bool foundTanker = false;
        int bestTankerPriority = int.MaxValue;
        float bestDistSq = float.MaxValue;

        TankUtility.FillMapTankers(map, MapTankersScratch);
        try
        {
            for (int i = 0; i < MapTankersScratch.Count; i++)
            {
                Pawn other = MapTankersScratch[i];
                if (other == candidate
                    || !other.IsFreeColonist
                    || other.Dead
                    || other.Downed
                    || other.Drafted
                    || other.InMentalState
                    || other.InBed()
                    || !other.Awake()
                    || (other.jobs?.jobQueue?.Count ?? 0) > 0)
                {
                    continue;
                }

                if (other.workSettings is not { EverWork: true } || !IsIdleOrWandering(other))
                {
                    continue;
                }

                if (other.WorkTypeIsDisabled(workType))
                {
                    continue;
                }

                if (workGiver != null
                    && (other.WorkTagIsDisabled(workGiver.def.workTags)
                        || workGiver.MissingRequiredCapacity(other) != null))
                {
                    continue;
                }

                int otherPriority = other.workSettings.GetPriority(workType);
                if (!TankerWorkPriorityRules.TankerHasEqualOrHigherPriority(candidatePriority, otherPriority))
                {
                    continue;
                }

                Hediff_HumanTank? otherTank = TankUtility.TryGetTank(other);
                if (otherTank == null || !tankerMatches(other, otherTank))
                {
                    continue;
                }

                if (target.IsForbidden(other))
                {
                    continue;
                }

                float distSq = (other.Position - target.Position).LengthHorizontalSquared;
                if (distSq > TankerWorkPriorityRules.DefaultMaxDeferralRadiusSquared)
                {
                    continue;
                }

                if (!other.CanReach(target, PathEndMode.Touch, Danger.Some))
                {
                    continue;
                }

                foundTanker = true;
                if (otherPriority < bestTankerPriority || (otherPriority == bestTankerPriority && distSq < bestDistSq))
                {
                    bestTankerPriority = otherPriority;
                    bestDistSq = distSq;
                }
            }
        }
        finally
        {
            MapTankersScratch.Clear();
        }

        bool defer = TankerWorkPriorityRules.ShouldDeferToMatchedTanker(
            forced: false,
            candidateIsMatchedTanker: false,
            candidateWorkPriority: candidatePriority,
            hasIdleReachableMatchedTanker: foundTanker,
            bestTankerWorkPriority: bestTankerPriority,
            bestTankerDistanceSquared: bestDistSq,
            maxDeferralRadiusSquared: TankerWorkPriorityRules.DefaultMaxDeferralRadiusSquared,
            inStarvationGraceWindow: false);

        if (defer)
        {
            Tracker.RecordDeferral(map.uniqueID, targetKey, currentTick);
        }

        return defer;
    }

    public static bool ShouldDeferMilkWork(
        WorkGiver? workGiver,
        Pawn candidate,
        Thing reachTarget,
        Pawn milkablePawn,
        ThingDef milkDef,
        bool forced,
        Func<Pawn, bool>? extraTankerPredicate = null)
    {
        if (forced || candidate == null || reachTarget == null || milkablePawn == null || milkDef == null)
        {
            return false;
        }

        Hediff_HumanTank? candidateTank = TankUtility.TryGetTank(candidate);
        bool candidateMatched = candidateTank != null && candidateTank.EstimateCanAddCount(milkDef, 1) > 0;

        return ShouldDeferNonTanker(
            candidate,
            reachTarget,
            workGiver,
            workGiver?.def?.workType,
            forced,
            candidateMatched,
            (otherPawn, otherTank) =>
                otherPawn != milkablePawn
                && otherTank.EstimateCanAddCount(milkDef, 1) > 0
                && (extraTankerPredicate == null || extraTankerPredicate(otherPawn)));
    }

    private static bool IsIdleOrWandering(Pawn pawn)
    {
        JobDef? cur = pawn.CurJobDef;
        return cur == null
            || cur == JobDefOf.Wait_Wander
            || cur == JobDefOf.GotoWander
            || cur == JobDefOf.Wait;
    }
}

[HarmonyPatch(typeof(WorkGiver_Refuel), nameof(WorkGiver_Refuel.HasJobOnThing), typeof(Pawn), typeof(Thing), typeof(bool))]
public static class Patch_WorkGiver_Refuel_TankerPreference
{
    public static void Postfix(WorkGiver_Refuel __instance, Pawn pawn, Thing t, bool forced, ref bool __result, bool __runOriginal)
    {
        if (!__runOriginal || !__result || forced || pawn == null || t == null || !TankUtility.HasAnyTankOnMap(pawn.Map))
        {
            return;
        }

        CompRefuelable? comp = t.TryGetComp<CompRefuelable>();
        if (comp == null || comp.Props.fuelFilter == null)
        {
            return;
        }

        int needed = comp.GetFuelCountToFullyRefuel();
        bool atomic = comp.Props.atomicFueling;

        bool TankCanRefuel(Hediff_HumanTank tank)
        {
            ThingDef? fuelDef = tank.FindFirstMatchingFuelDef(comp.Props.fuelFilter);
            if (fuelDef == null)
            {
                return false;
            }

            int stored = tank.CountStored(fuelDef);
            return stored > 0 && (!atomic || stored >= needed);
        }

        Hediff_HumanTank? candidateTank = TankUtility.TryGetTank(pawn);
        bool candidateMatched = candidateTank != null && TankCanRefuel(candidateTank);

        if (TankerWorkAffinity.ShouldDeferNonTanker(
                pawn,
                t,
                __instance,
                __instance.def?.workType,
                forced,
                candidateMatched,
                (_, otherTank) => TankCanRefuel(otherTank)))
        {
            __result = false;
        }
    }
}

[HarmonyPatch(typeof(WorkGiver_GatherAnimalBodyResources), nameof(WorkGiver_GatherAnimalBodyResources.HasJobOnThing), typeof(Pawn), typeof(Thing), typeof(bool))]
public static class Patch_WorkGiver_Milk_TankerPreference
{
    public static void Postfix(WorkGiver_GatherAnimalBodyResources __instance, Pawn pawn, Thing t, bool forced, ref bool __result, bool __runOriginal)
    {
        if (!__runOriginal || !__result || forced || __instance is not WorkGiver_Milk || pawn == null || t is not Pawn animal || !TankUtility.HasAnyTankOnMap(pawn.Map))
        {
            return;
        }

        CompMilkable? milkable = animal.TryGetComp<CompMilkable>();
        ThingDef? milkDef = milkable?.Props.milkDef;
        if (milkDef == null)
        {
            return;
        }

        if (TankerWorkAffinity.ShouldDeferMilkWork(__instance, pawn, animal, animal, milkDef, forced))
        {
            __result = false;
        }
    }
}

[HarmonyPatch(typeof(WorkGiver_DoBill), nameof(WorkGiver_DoBill.JobOnThing), typeof(Pawn), typeof(Thing), typeof(bool))]
public static class Patch_WorkGiver_DoBill_ForcedScope
{
    public static void Prefix(WorkGiver_DoBill __instance, Pawn pawn, Thing thing, bool forced, out BillScanContext __state)
    {
        __state = TankerWorkAffinity.PushBillScan(__instance, pawn, thing, forced);
    }

    public static void Finalizer(BillScanContext __state)
    {
        TankerWorkAffinity.PopBillScan(__state);
    }
}

[HarmonyPatch(typeof(Bill), nameof(Bill.PawnAllowedToStartAnew), typeof(Pawn))]
public static class Patch_Bill_LiquidCraft_TankerPreference
{
    public static void Postfix(Bill __instance, Pawn p, ref bool __result, bool __runOriginal)
    {
        if (!__runOriginal || !__result || p == null || p.Drafted || !TankUtility.HasAnyTankOnMap(p.Map))
        {
            return;
        }

        // Only activate inside an unforced WorkGiver_DoBill.JobOnThing scan for this exact pawn & bench
        // (avoids interfering with OptimalWork's SkillRoutingAdapter candidate probes or external callers)
        BillScanContext active = TankerWorkAffinity.ActiveBillScan;
        if (active.Scanner == null || active.Forced || active.Pawn != p)
        {
            return;
        }

        RecipeDef? recipe = __instance?.recipe;
        if (recipe?.products == null || recipe.products.Count == 0 || __instance?.billStack?.billGiver is not Thing bench || active.Bench != bench)
        {
            return;
        }

        ThingDef? liquidProduct = null;
        for (int i = 0; i < recipe.products.Count; i++)
        {
            ThingDef? prod = recipe.products[i]?.thingDef;
            if (prod != null && LiquidCatalog.IsStorableLiquid(prod))
            {
                liquidProduct = prod;
                break;
            }
        }

        if (liquidProduct == null)
        {
            return;
        }

        WorkTypeDef? workType = recipe.requiredGiverWorkType ?? active.Scanner.def?.workType;
        if (workType == null)
        {
            return;
        }

        Hediff_HumanTank? candidateTank = TankUtility.TryGetTank(p);
        bool candidateMatched = candidateTank != null && candidateTank.EstimateCanAddCount(liquidProduct, 1) > 0;

        if (TankerWorkAffinity.ShouldDeferNonTanker(
                p,
                bench,
                active.Scanner,
                workType,
                forced: false,
                candidateMatched,
                (otherPawn, otherTank) =>
                {
                    if (otherTank.EstimateCanAddCount(liquidProduct, 1) <= 0)
                    {
                        return false;
                    }

                    if (__instance.PawnRestriction != null && __instance.PawnRestriction != otherPawn)
                    {
                        return false;
                    }

                    if (__instance.SlavesOnly && !otherPawn.IsSlave)
                    {
                        return false;
                    }

                    if (__instance.MechsOnly)
                    {
                        return false;
                    }

                    if (ModsConfig.BiotechActive && recipe.mechanitorOnlyRecipe && !MechanitorUtility.IsMechanitor(otherPawn))
                    {
                        return false;
                    }

                    if (recipe.FirstSkillRequirementPawnDoesntSatisfy(otherPawn) != null)
                    {
                        return false;
                    }

                    if (recipe.workSkill != null)
                    {
                        SkillRecord? skill = otherPawn.skills?.GetSkill(recipe.workSkill);
                        if (skill == null || skill.TotallyDisabled || skill.Level < __instance.allowedSkillRange.min || skill.Level > __instance.allowedSkillRange.max)
                        {
                            return false;
                        }
                    }

                    return true;
                }))
        {
            __result = false;
        }
    }
}
