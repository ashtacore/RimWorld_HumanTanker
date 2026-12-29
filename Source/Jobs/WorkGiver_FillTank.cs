using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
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
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        return tank == null || tank.RemainingEffectiveCapacityLiters < TankMath.MinUnitLiters;
    }

    public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
    {
        return (IEnumerable<Thing>?)pawn.Map?.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver)
            ?? System.Array.Empty<Thing>();
    }

    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null || t == null || t.Destroyed || !t.Spawned || t.IsForbidden(pawn))
        {
            return false;
        }

        if (!LiquidCatalog.IsStorableLiquid(t.def) || !tank.AllowsLiquid(t.def))
        {
            return false;
        }

        if (tank.EstimateCanAddCount(t.def, t.stackCount) <= 0)
        {
            return false;
        }

        if (!forced && !ShouldPullStackIntoTank(pawn, tank, t))
        {
            return false;
        }

        return pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some);
    }

    public override Job? JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null || pawn.Map == null)
        {
            return null;
        }

        Job job = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_FillTank, t);
        float remainingAfterFirst = tank.RemainingEffectiveCapacityLiters
            - System.Math.Min(t.stackCount, tank.EstimateCanAddCount(t.def, t.stackCount)) * TankMath.ComputeUnitLiters(t.def.BaseMass);

        if (remainingAfterFirst >= TankMath.MinUnitLiters)
        {
            List<Thing> sameDefThings = pawn.Map.listerThings.ThingsOfDef(t.def);
            List<HaulSourceCandidate> candidates = new();
            List<Thing> candidateThings = new();
            IntVec3 origin = t.Position;

            for (int i = 0; i < sameDefThings.Count; i++)
            {
                Thing other = sameDefThings[i];
                if (other == t || other.Destroyed || !other.Spawned || other.IsForbidden(pawn))
                {
                    continue;
                }

                if (!forced && !ShouldPullStackIntoTank(pawn, tank, other))
                {
                    continue;
                }

                if (!pawn.CanReserveAndReach(other, PathEndMode.ClosestTouch, Danger.Some))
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

            List<int> selected = BulkHaulPlanner.PlanBulkHaulIndices(remainingAfterFirst, candidates);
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
        if (currentPriority < tank.Priority)
        {
            return true;
        }

        // Smart bulk hauling: also allow filling when a higher-priority stockpile exists elsewhere on the map
        if (StoreUtility.TryFindBestBetterStorageFor(
                stack,
                pawn,
                pawn.Map,
                currentPriority,
                pawn.Faction,
                out _,
                out _,
                needAccurateResult: false))
        {
            return true;
        }

        return false;
    }
}
