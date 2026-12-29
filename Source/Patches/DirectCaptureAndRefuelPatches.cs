using System;
using System.Collections.Generic;
using HarmonyLib;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Jobs;
using HumanTanker.Storage;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Patches;

internal static class DirectCaptureContext
{
    [ThreadStatic]
    private static Pawn? _activePawn;

    public static Pawn? ActivePawn => _activePawn;

    public static IDisposable Enter(Pawn pawn) => new Scope(pawn);

    private sealed class Scope : IDisposable
    {
        private readonly Pawn? _previous;
        private bool _disposed;

        public Scope(Pawn pawn)
        {
            _previous = _activePawn;
            _activePawn = pawn;
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                _activePawn = _previous;
            }
        }
    }
}

[HarmonyPatch(typeof(GenRecipe), nameof(GenRecipe.MakeRecipeProducts))]
public static class Patch_GenRecipe_MakeRecipeProducts_DirectCapture
{
    public static IEnumerable<Thing> Postfix(IEnumerable<Thing> __result, Pawn worker)
    {
        Hediff_HumanTank? tank = TankUtility.TryGetTank(worker);
        bool isIngest = worker?.CurJobDef == JobDefOf.Ingest;

        foreach (Thing product in __result)
        {
            if (product == null)
            {
                continue;
            }

            if (!product.Destroyed && tank != null
                && BulkHaulPlanner.ShouldInterceptDirectCapture(
                    hasTank: true,
                    isIngestJob: isIngest,
                    liquidAllowedByTank: tank.AllowsLiquid(product.def),
                    remainingCapacityLiters: tank.RemainingEffectiveCapacityLiters))
            {
                tank.TryAddLiquid(product);
                if (product.Destroyed || product.stackCount <= 0)
                {
                    continue;
                }
            }

            yield return product;
        }
    }
}

[HarmonyPatch(typeof(CompHasGatherableBodyResource), nameof(CompHasGatherableBodyResource.Gathered), typeof(Pawn))]
public static class Patch_CompMilkable_Gathered_DirectCapture
{
    public static void Prefix(CompHasGatherableBodyResource __instance, Pawn doer, out IDisposable? __state)
    {
        __state = null;
        if (__instance is not CompMilkable || doer == null)
        {
            return;
        }

        if (TankUtility.HasTank(doer))
        {
            __state = DirectCaptureContext.Enter(doer);
        }
    }

    public static void Finalizer(IDisposable? __state)
    {
        __state?.Dispose();
    }
}

[HarmonyPatch(typeof(GenPlace), nameof(GenPlace.TryPlaceThing),
    typeof(Thing), typeof(IntVec3), typeof(Map), typeof(ThingPlaceMode),
    typeof(Action<Thing, int>), typeof(Predicate<IntVec3>), typeof(Rot4?), typeof(int))]
public static class Patch_GenPlace_DirectCaptureIntercept
{
    public static bool Prefix(Thing thing, ref bool __result)
    {
        Pawn? pawn = DirectCaptureContext.ActivePawn;
        if (pawn == null || thing == null || thing.Destroyed)
        {
            return true;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        bool isIngest = pawn.CurJobDef == JobDefOf.Ingest;
        if (tank == null || !BulkHaulPlanner.ShouldInterceptDirectCapture(
                hasTank: true,
                isIngestJob: isIngest,
                liquidAllowedByTank: tank.AllowsLiquid(thing.def),
                remainingCapacityLiters: tank.RemainingEffectiveCapacityLiters))
        {
            return true;
        }

        tank.TryAddLiquid(thing);
        if (thing.Destroyed || thing.stackCount <= 0)
        {
            __result = true;
            return false;
        }

        return true;
    }
}

[HarmonyPatch(typeof(RefuelWorkGiverUtility), nameof(RefuelWorkGiverUtility.CanRefuel), typeof(Pawn), typeof(Thing), typeof(bool))]
public static class Patch_RefuelWorkGiverUtility_CanRefuel
{
    public static void Postfix(Pawn pawn, Thing t, bool forced, ref bool __result, bool __runOriginal)
    {
        if (!__runOriginal || __result || pawn == null || t == null)
        {
            return;
        }

        CompRefuelable? comp = t.TryGetComp<CompRefuelable>();
        if (comp == null || comp.IsFull || (!forced && !comp.ShouldAutoRefuelNow))
        {
            return;
        }

        if (t.IsForbidden(pawn) || !pawn.CanReserveAndReach(t, PathEndMode.Touch, Danger.Some))
        {
            return;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank != null && tank.FindFirstMatchingFuelDef(comp.Props.fuelFilter) != null)
        {
            __result = true;
        }
    }
}

[HarmonyPatch(typeof(RefuelWorkGiverUtility), nameof(RefuelWorkGiverUtility.RefuelJob),
    typeof(Pawn), typeof(Thing), typeof(bool), typeof(JobDef), typeof(JobDef))]
public static class Patch_RefuelWorkGiverUtility_RefuelJob
{
    public static bool Prefix(Pawn pawn, Thing t, ref Job? __result)
    {
        if (pawn == null || t == null)
        {
            return true;
        }

        CompRefuelable? comp = t.TryGetComp<CompRefuelable>();
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (comp == null || tank == null || comp.GetFuelCountToFullyRefuel() <= 0)
        {
            return true;
        }

        if (tank.FindFirstMatchingFuelDef(comp.Props.fuelFilter) == null)
        {
            return true;
        }

        __result = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_RefuelFromTank, t);
        return false;
    }
}
