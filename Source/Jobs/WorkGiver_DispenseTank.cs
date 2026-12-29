using HumanTanker.Implants;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Jobs;

public sealed class WorkGiver_DispenseTank : WorkGiver
{
    public override bool ShouldSkip(Pawn pawn, bool forced = false)
    {
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        return tank == null || tank.StoredLiters <= 0f;
    }

    public override Job? NonScanJob(Pawn pawn)
    {
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null || pawn.Map == null || tank.StoredLiters <= 0f)
        {
            return null;
        }

        Job? job = TryMakeDispenseJobForChamber(pawn, tank, tank.ChamberA, tank.GetStoreSettingsForChamber(0).Priority);
        if (job != null)
        {
            return job;
        }

        if (tank.IsDualTank)
        {
            return TryMakeDispenseJobForChamber(pawn, tank, tank.ChamberB, tank.GetStoreSettingsForChamber(1).Priority);
        }

        return null;
    }

    private static Job? TryMakeDispenseJobForChamber(
        Pawn pawn,
        Hediff_HumanTank tank,
        ThingOwner<Thing> chamber,
        StoragePriority chamberPriority)
    {
        if (chamber.Count == 0)
        {
            return null;
        }

        Thing sample = chamber[0];
        if (sample == null || sample.Destroyed)
        {
            return null;
        }

        StoragePriority effectivePriority = tank.AllowsLiquid(sample.def) ? chamberPriority : StoragePriority.Unstored;
        if (!StoreUtility.TryFindBestBetterStorageFor(
                sample,
                pawn,
                pawn.Map,
                effectivePriority,
                pawn.Faction,
                out IntVec3 foundCell,
                out _,
                needAccurateResult: true))
        {
            return null;
        }

        if (!foundCell.IsValid || !pawn.CanReserveAndReach(foundCell, PathEndMode.ClosestTouch, Danger.Some))
        {
            return null;
        }

        Job job = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_DispenseTank, foundCell);
        job.count = tank.CountStored(sample.def);
        return job;
    }
}
