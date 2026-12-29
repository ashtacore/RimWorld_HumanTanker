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

internal static class TankerWorkAffinity
{
    private static readonly TankerDeferralTracker Tracker = new();
    private static int _lastMapId = -1;

    [ThreadStatic]
    private static bool _inForcedBillScan;

    public static bool InForcedBillScan => _inForcedBillScan;

    public static IDisposable EnterForcedBillScan(bool forced) => new ForcedScope(forced);

    public static bool ShouldDeferNonTanker(
        Pawn candidate,
        Thing target,
        WorkTypeDef? workType,
        bool forced,
        bool candidateIsMatchedTanker,
        Func<Pawn, Hediff_HumanTank, bool> tankerMatches)
    {
        if (forced || candidateIsMatchedTanker || candidate == null || target == null || workType == null || candidate.Map == null)
        {
            return false;
        }

        Map map = candidate.Map;
        if (_lastMapId != map.uniqueID)
        {
            _lastMapId = map.uniqueID;
            Tracker.Clear();
        }

        int currentTick = Find.TickManager?.TicksGame ?? 0;
        int targetKey = target.thingIDNumber;
        bool inGrace = Tracker.IsInStarvationGraceWindow(targetKey, currentTick);
        if (inGrace)
        {
            return false;
        }

        int candidatePriority = candidate.workSettings?.GetPriority(workType) ?? 0;
        bool foundTanker = false;
        int bestTankerPriority = int.MaxValue;
        float bestDistSq = float.MaxValue;

        List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned;
        for (int i = 0; i < colonists.Count; i++)
        {
            Pawn other = colonists[i];
            if (other == candidate || other.Dead || other.Downed || other.Drafted || other.InMentalState || other.InBed())
            {
                continue;
            }

            if (!IsIdleOrWandering(other))
            {
                continue;
            }

            int otherPriority = other.workSettings?.GetPriority(workType) ?? 0;
            if (!TankerWorkPriorityRules.TankerHasEqualOrHigherPriority(candidatePriority, otherPriority))
            {
                continue;
            }

            Hediff_HumanTank? otherTank = TankUtility.TryGetTank(other);
            if (otherTank == null || !tankerMatches(other, otherTank))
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
            Tracker.RecordDeferral(targetKey, currentTick);
        }

        return defer;
    }

    private static bool IsIdleOrWandering(Pawn pawn)
    {
        JobDef? cur = pawn.CurJobDef;
        return cur == null
            || cur == JobDefOf.Wait_Wander
            || cur == JobDefOf.GotoWander
            || cur == JobDefOf.Wait;
    }

    private sealed class ForcedScope : IDisposable
    {
        private readonly bool _prev;
        private bool _disposed;

        public ForcedScope(bool forced)
        {
            _prev = _inForcedBillScan;
            _inForcedBillScan = forced;
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                _inForcedBillScan = _prev;
            }
        }
    }
}

[HarmonyPatch(typeof(WorkGiver_Refuel), nameof(WorkGiver_Refuel.HasJobOnThing), typeof(Pawn), typeof(Thing), typeof(bool))]
public static class Patch_WorkGiver_Refuel_TankerPreference
{
    public static void Postfix(WorkGiver_Refuel __instance, Pawn pawn, Thing t, bool forced, ref bool __result, bool __runOriginal)
    {
        if (!__runOriginal || !__result || forced || pawn == null || t == null)
        {
            return;
        }

        CompRefuelable? comp = t.TryGetComp<CompRefuelable>();
        if (comp == null || comp.Props.fuelFilter == null)
        {
            return;
        }

        Hediff_HumanTank? candidateTank = TankUtility.TryGetTank(pawn);
        bool candidateMatched = candidateTank != null && candidateTank.FindFirstMatchingFuelDef(comp.Props.fuelFilter) != null;

        if (TankerWorkAffinity.ShouldDeferNonTanker(
                pawn,
                t,
                __instance.def?.workType,
                forced,
                candidateMatched,
                (_, otherTank) => otherTank.FindFirstMatchingFuelDef(comp.Props.fuelFilter) != null))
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
        if (!__runOriginal || !__result || forced || __instance is not WorkGiver_Milk || pawn == null || t is not Pawn animal)
        {
            return;
        }

        CompMilkable? milkable = animal.TryGetComp<CompMilkable>();
        ThingDef? milkDef = milkable?.Props.milkDef;
        if (milkDef == null)
        {
            return;
        }

        Hediff_HumanTank? candidateTank = TankUtility.TryGetTank(pawn);
        bool candidateMatched = candidateTank != null && candidateTank.EstimateCanAddCount(milkDef, 1) > 0;

        if (TankerWorkAffinity.ShouldDeferNonTanker(
                pawn,
                animal,
                __instance.def?.workType,
                forced,
                candidateMatched,
                (_, otherTank) => otherTank.EstimateCanAddCount(milkDef, 1) > 0))
        {
            __result = false;
        }
    }
}

[HarmonyPatch(typeof(WorkGiver_DoBill), nameof(WorkGiver_DoBill.JobOnThing), typeof(Pawn), typeof(Thing), typeof(bool))]
public static class Patch_WorkGiver_DoBill_ForcedScope
{
    public static void Prefix(bool forced, out IDisposable __state)
    {
        __state = TankerWorkAffinity.EnterForcedBillScan(forced);
    }

    public static void Finalizer(IDisposable? __state)
    {
        __state?.Dispose();
    }
}

[HarmonyPatch(typeof(Bill), nameof(Bill.PawnAllowedToStartAnew), typeof(Pawn))]
public static class Patch_Bill_LiquidCraft_TankerPreference
{
    public static void Postfix(Bill __instance, Pawn p, ref bool __result, bool __runOriginal)
    {
        if (!__runOriginal || !__result || TankerWorkAffinity.InForcedBillScan || p == null || p.Drafted)
        {
            return;
        }

        RecipeDef? recipe = __instance?.recipe;
        if (recipe?.products == null || recipe.products.Count == 0 || __instance?.billStack?.billGiver is not Thing bench)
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

        WorkTypeDef? workType = recipe.requiredGiverWorkType ?? WorkTypeDefOf.Crafting;
        Hediff_HumanTank? candidateTank = TankUtility.TryGetTank(p);
        bool candidateMatched = candidateTank != null && candidateTank.EstimateCanAddCount(liquidProduct, 1) > 0;

        if (TankerWorkAffinity.ShouldDeferNonTanker(
                p,
                bench,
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
