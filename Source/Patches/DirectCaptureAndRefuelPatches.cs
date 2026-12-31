using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Jobs;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Patches;

internal static class DirectCaptureContext
{
    [ThreadStatic]
    private static Pawn? _activePawn;

    [ThreadStatic]
    private static bool _suppressNestedGenPlace;

    public static Pawn? ActivePawn => _suppressNestedGenPlace ? null : _activePawn;

    public static IDisposable Enter(Pawn pawn) => new Scope(pawn);

    public static IDisposable SuppressNested() => new SuppressScope();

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

    private sealed class SuppressScope : IDisposable
    {
        private readonly bool _previous;
        private bool _disposed;

        public SuppressScope()
        {
            _previous = _suppressNestedGenPlace;
            _suppressNestedGenPlace = true;
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                _suppressNestedGenPlace = _previous;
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
                    liquidAllowedByTank: tank.AllowsLiquid(product),
                    remainingCapacityLiters: tank.RemainingEffectiveCapacityLiters))
            {
                int originalCount = product.stackCount;
                int added = tank.TryAddLiquid(product);
                if (added >= originalCount || product.Destroyed || product.stackCount <= 0 || product.holdingOwner != null)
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
                liquidAllowedByTank: tank.AllowsLiquid(thing),
                remainingCapacityLiters: tank.RemainingEffectiveCapacityLiters))
        {
            return true;
        }

        int originalCount = thing.stackCount;
        int added;
        using (DirectCaptureContext.SuppressNested())
        {
            added = tank.TryAddLiquid(thing);
        }

        if (added >= originalCount || thing.Destroyed || thing.stackCount <= 0 || thing.holdingOwner != null)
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
    private static readonly List<Pawn> MapTankersScratch = new(8);

    public static void Postfix(Pawn pawn, Thing t, bool forced, ref bool __result, bool __runOriginal)
    {
        if (!__runOriginal || __result || pawn == null || t == null || !TankUtility.HasAnyTankOnMap(pawn.Map))
        {
            return;
        }

        if (CanRefuelFromTank(pawn, t, forced) || FindFuelVatForRefuel(pawn, t, forced) != null)
        {
            JobFailReason.Clear();
            __result = true;
        }
    }

    internal static bool IsRefuelableReadyForActor(Pawn pawn, Thing t, bool forced, out CompRefuelable? comp)
    {
        comp = t.TryGetComp<CompRefuelable>();
        if (comp == null || comp.IsFull || t.Fogged() || t.IsBurning() || t.IsForbidden(pawn))
        {
            return false;
        }

        Faction expectedFaction = pawn.IsPrisonerOfColony ? Faction.OfPlayer : pawn.Faction;
        if (t.Faction != expectedFaction)
        {
            return false;
        }

        if (!forced && (!comp.allowAutoRefuel || !comp.ShouldAutoRefuelNow))
        {
            return false;
        }

        if (!comp.Props.allowRefuelIfNotEmpty && comp.FuelPercentOfMax > 0f)
        {
            return false;
        }

        if (t.TryGetComp<CompInteractable>() is { Props.cooldownPreventsRefuel: true, OnCooldown: true })
        {
            return false;
        }

        return pawn.CanReserveAndReach(t, PathEndMode.Touch, Danger.Some, ignoreOtherReservations: forced);
    }

    internal static bool CanRefuelFromTank(Pawn pawn, Thing t, bool forced)
    {
        if (!IsRefuelableReadyForActor(pawn, t, forced, out CompRefuelable? comp) || comp == null)
        {
            return false;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null)
        {
            return false;
        }

        ThingDef? matchingFuel = tank.FindFirstMatchingFuelDef(comp.Props.fuelFilter);
        if (matchingFuel == null)
        {
            return false;
        }

        int needed = comp.GetFuelCountToFullyRefuel();
        int stored = tank.CountStored(matchingFuel);
        return stored > 0 && (!comp.Props.atomicFueling || stored >= needed);
    }

    internal static Pawn? FindFuelVatForRefuel(Pawn pawn, Thing t, bool forced)
    {
        if (pawn.Map == null || !TankUtility.HasAnyTankOnMap(pawn.Map) || !IsRefuelableReadyForActor(pawn, t, forced, out CompRefuelable? comp) || comp?.Props.fuelFilter == null)
        {
            return null;
        }

        int needed = comp.GetFuelCountToFullyRefuel();
        if (needed <= 0)
        {
            return null;
        }

        Pawn? bestVat = null;
        float bestDistSq = float.MaxValue;
        IntVec3 origin = t.Position;

        TankUtility.FillMapTankers(pawn.Map, MapTankersScratch);
        try
        {
            ScanVatListForFuel(MapTankersScratch, pawn, comp, needed, forced, origin, ref bestVat, ref bestDistSq);
        }
        finally
        {
            MapTankersScratch.Clear();
        }

        return bestVat;
    }

    private static void ScanVatListForFuel(
        List<Pawn> candidates,
        Pawn worker,
        CompRefuelable comp,
        int needed,
        bool forced,
        IntVec3 origin,
        ref Pawn? bestVat,
        ref float bestDistSq)
    {
        for (int i = 0; i < candidates.Count; i++)
        {
            Pawn vat = candidates[i];
            if (vat == null
                || vat == worker
                || (!vat.IsColonist && !vat.IsSlaveOfColony && !vat.IsPrisonerOfColony))
            {
                continue;
            }

            Hediff_HumanTank? tank = TankUtility.TryGetTank(vat);
            if (!DirectTankFeedRules.CanUseTankerForExternalDirectAccess(
                    samePawn: false,
                    tankerSpawned: vat.Spawned,
                    tankerDead: vat.Dead,
                    tankerDrafted: vat.Drafted,
                    tankerHostileToActor: vat.HostileTo(worker),
                    tankerInAggroMentalState: vat.InAggroMentalState,
                    tankerPrisonBreaking: PrisonBreakUtility.IsPrisonBreaking(vat),
                    tankerActivelyMoving: vat.pather != null && vat.pather.MovingNow,
                    hasTank: tank != null))
            {
                continue;
            }

            if ((!forced && vat.IsForbidden(worker)) || tank == null)
            {
                continue;
            }

            ThingDef? fuelDef = tank.FindFirstMatchingFuelDef(comp.Props.fuelFilter);
            if (fuelDef == null)
            {
                continue;
            }

            int stored = tank.CountStored(fuelDef);
            int carryCap = worker.carryTracker.AvailableStackSpace(fuelDef);
            if (stored <= 0 || carryCap <= 0 || (comp.Props.atomicFueling && (stored < needed || carryCap < needed)))
            {
                continue;
            }

            float distSq = (vat.Position - origin).LengthHorizontalSquared;
            if (distSq >= bestDistSq)
            {
                continue;
            }

            if (!worker.CanReserveAndReach(vat, PathEndMode.Touch, Danger.Some, ignoreOtherReservations: forced))
            {
                continue;
            }

            bestDistSq = distSq;
            bestVat = vat;
        }
    }
}

[HarmonyPatch(typeof(RefuelWorkGiverUtility), nameof(RefuelWorkGiverUtility.RefuelJob),
    typeof(Pawn), typeof(Thing), typeof(bool), typeof(JobDef), typeof(JobDef))]
public static class Patch_RefuelWorkGiverUtility_RefuelJob
{
    private static readonly Func<Pawn, Thing, Thing?>? FindBestFuelDelegate = CreateFindBestFuelDelegate();
    private static readonly Func<Pawn, Thing, List<Thing>?>? FindAllFuelDelegate = CreateFindAllFuelDelegate();

    private static Func<Pawn, Thing, Thing?>? CreateFindBestFuelDelegate()
    {
        MethodInfo? method = AccessTools.Method(
            typeof(RefuelWorkGiverUtility),
            "FindBestFuel",
            new[] { typeof(Pawn), typeof(Thing) });
        return method != null
            ? AccessTools.MethodDelegate<Func<Pawn, Thing, Thing?>>(method)
            : null;
    }

    private static Func<Pawn, Thing, List<Thing>?>? CreateFindAllFuelDelegate()
    {
        MethodInfo? method = AccessTools.Method(
            typeof(RefuelWorkGiverUtility),
            "FindAllFuel",
            new[] { typeof(Pawn), typeof(Thing) });
        return method != null
            ? AccessTools.MethodDelegate<Func<Pawn, Thing, List<Thing>?>>(method)
            : null;
    }

    public static bool Prefix(Pawn pawn, Thing t, bool forced, ref Job? __result)
    {
        if (pawn == null || t == null || !TankUtility.HasAnyTankOnMap(pawn.Map))
        {
            return true;
        }

        if (Patch_RefuelWorkGiverUtility_CanRefuel.CanRefuelFromTank(pawn, t, forced))
        {
            __result = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_RefuelFromTank, t);
            return false;
        }

        CompRefuelable? comp = t.TryGetComp<CompRefuelable>();
        if (comp == null)
        {
            return true;
        }

        bool vanillaHasFuel;
        if (comp.Props.atomicFueling)
        {
            if (FindAllFuelDelegate == null)
            {
                return true;
            }

            List<Thing>? allFuel = FindAllFuelDelegate(pawn, t);
            vanillaHasFuel = allFuel != null && allFuel.Count > 0;
        }
        else
        {
            if (FindBestFuelDelegate == null)
            {
                return true;
            }

            Thing? bestFuel = FindBestFuelDelegate(pawn, t);
            vanillaHasFuel = bestFuel != null;
        }

        if (vanillaHasFuel)
        {
            return true;
        }

        Pawn? fuelVat = Patch_RefuelWorkGiverUtility_CanRefuel.FindFuelVatForRefuel(pawn, t, forced);
        if (fuelVat != null)
        {
            __result = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_RefuelFromVat, t, fuelVat);
            return false;
        }

        // Prevent vanilla RefuelJob from throwing ArgumentNullException on atomicFueling or emitting a broken null-target Refuel job.
        __result = null;
        return false;
    }
}
