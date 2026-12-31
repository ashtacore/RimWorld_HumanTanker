using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Integrations;
using HumanTanker.Storage;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Jobs;

public sealed class WorkGiver_FillTank : WorkGiver_Scanner
{
    public override PathEndMode PathEndMode => PathEndMode.ClosestTouch;

    public override bool ShouldSkip(Pawn pawn, bool forced = false)
    {
        if (pawn.IsPrisonerOfColony && !PrisonExpandedBridge.AllowsTankWork(pawn))
        {
            return true;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        return tank == null
            || tank.RemainingEffectiveCapacityLiters < TankMath.MinUnitLiters
            || !LiquidCatalog.HasAnyAllowedLiquidOnMap(pawn.Map, tank);
    }

    public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
    {
        Map? map = pawn?.Map;
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (map == null || tank == null)
        {
            yield break;
        }

        IReadOnlyList<ThingDef> defs = LiquidCatalog.LiquidDefs;
        for (int i = 0; i < defs.Count; i++)
        {
            ThingDef def = defs[i];
            if (!tank.AllowsLiquid(def))
            {
                continue;
            }

            List<Thing> things = map.listerThings.ThingsOfDef(def);
            for (int j = 0; j < things.Count; j++)
            {
                yield return things[j];
            }
        }
    }

    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null || t == null || t.Destroyed || !t.Spawned || t.IsBurning() || IsThingForbiddenForActor(pawn, t))
        {
            return false;
        }

        if (pawn.IsPrisonerOfColony && !PrisonExpandedBridge.IsCellAllowedForPrisoner(pawn, t.Position))
        {
            return false;
        }

        if (!LiquidCatalog.IsStorableLiquid(t.def) || !tank.AllowsLiquid(t))
        {
            return false;
        }

        if (tank.EstimateCanAddCount(t, t.stackCount) <= 0)
        {
            return false;
        }

        if (!forced && !ShouldPullStackIntoTank(pawn, tank, t))
        {
            return false;
        }

        return pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some, ignoreOtherReservations: forced);
    }

    public override Job? JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null || pawn.Map == null)
        {
            return null;
        }

        Job job = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_FillTank, t);
        int maxForDef = tank.EstimateCanAddCount(t, int.MaxValue);
        int firstTake = System.Math.Min(t.stackCount, maxForDef);
        int remainingUnitsForDef = System.Math.Max(0, maxForDef - firstTake);
        float remainingLitersForDef = remainingUnitsForDef * TankMath.ComputeUnitLiters(t.def.BaseMass);

        if (remainingLitersForDef >= TankMath.MinUnitLiters)
        {
            List<Thing> sameDefThings = pawn.Map.listerThings.ThingsOfDef(t.def);
            PrisonExpandedSectorContext sectorCtx = PrisonExpandedBridge.GetSectorContext(pawn);
            List<HaulSourceCandidate> candidates = new();
            List<Thing> candidateThings = new();
            IntVec3 origin = t.Position;

            for (int i = 0; i < sameDefThings.Count; i++)
            {
                Thing other = sameDefThings[i];
                if (other == t
                    || other.Destroyed
                    || !other.Spawned
                    || other.IsBurning()
                    || IsThingForbiddenForActor(pawn, other)
                    || !PrisonExpandedBridge.IsCellAllowed(in sectorCtx, other.Position)
                    || tank.EstimateCanAddCount(other, 1) <= 0)
                {
                    continue;
                }

                if (!forced && !ShouldPullStackIntoTank(pawn, tank, other))
                {
                    continue;
                }

                if (!pawn.CanReserveAndReach(other, PathEndMode.ClosestTouch, Danger.Some, ignoreOtherReservations: forced))
                {
                    continue;
                }

                int idx = candidateThings.Count;
                candidateThings.Add(other);
                candidates.Add(new HaulSourceCandidate(
                    idx,
                    (other.Position - origin).LengthHorizontalSquared,
                    TankMath.ComputeUnitLiters(other.def.BaseMass),
                    other.stackCount));
            }

            List<int> selected = BulkHaulPlanner.PlanBulkHaulIndices(remainingLitersForDef, candidates);
            if (selected.Count > 0)
            {
                job.targetQueueA = new List<LocalTargetInfo>(selected.Count);
                for (int i = 0; i < selected.Count; i++)
                {
                    job.targetQueueA.Add(candidateThings[selected[i]]);
                }
            }
        }

        return job;
    }

    private static bool ShouldPullStackIntoTank(Pawn pawn, Hediff_HumanTank tank, Thing stack)
    {
        StoragePriority currentPriority = StoreUtility.CurrentStoragePriorityOf(stack);
        StoragePriority targetChamberPriority = tank.GetEffectivePriorityForThing(stack);
        if (currentPriority < targetChamberPriority)
        {
            return true;
        }

        // Smart bulk hauling: also allow filling when a higher-priority stockpile cell exists elsewhere on the map
        Faction expectedFaction = pawn.IsPrisonerOfColony ? Faction.OfPlayer : pawn.Faction;
        if (PrisonExpandedBridge.TryFindBestBetterStoreCell(
                stack,
                pawn,
                pawn.Map,
                currentPriority,
                expectedFaction,
                out IntVec3 betterCell,
                needAccurateResult: false) && betterCell.IsValid)
        {
            return true;
        }

        return false;
    }

    private static bool IsThingForbiddenForActor(Pawn pawn, Thing thing)
    {
        return thing.IsForbidden(pawn) || (pawn.IsPrisonerOfColony && thing.IsForbidden(Faction.OfPlayer));
    }
}
