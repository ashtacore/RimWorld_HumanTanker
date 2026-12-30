using HumanTanker.Implants;
using HumanTanker.Integrations;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Jobs;

public sealed class WorkGiver_DispenseTank : WorkGiver
{
    public override bool ShouldSkip(Pawn pawn, bool forced = false)
    {
        if (pawn.IsPrisonerOfColony && !PrisonExpandedBridge.AllowsTankWork(pawn))
        {
            return true;
        }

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

        Job? job = TryMakeDispenseJobForChamber(pawn, tank, tank.ChamberA, tank.GetStoreSettingsForChamber(0));
        if (job != null)
        {
            return job;
        }

        if (tank.IsDualTank)
        {
            return TryMakeDispenseJobForChamber(pawn, tank, tank.ChamberB, tank.GetStoreSettingsForChamber(1));
        }

        return null;
    }

    private static Job? TryMakeDispenseJobForChamber(
        Pawn pawn,
        Hediff_HumanTank tank,
        ThingOwner<Thing> chamber,
        StorageSettings chamberSettings)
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

        StoragePriority effectivePriority = chamberSettings.AllowedToAccept(sample.def)
            ? chamberSettings.Priority
            : StoragePriority.Unstored;

        Faction expectedFaction = pawn.IsPrisonerOfColony ? Faction.OfPlayer : pawn.Faction;
        if (!PrisonExpandedBridge.TryFindBestBetterStoreCell(
                sample,
                pawn,
                pawn.Map,
                effectivePriority,
                expectedFaction,
                out IntVec3 foundCell,
                needAccurateResult: true))
        {
            return null;
        }

        if (!foundCell.IsValid || !pawn.CanReserveAndReach(foundCell, PathEndMode.ClosestTouch, Danger.Some))
        {
            return null;
        }

        int cellSpace = foundCell.GetItemStackSpaceLeftFor(pawn.Map, sample.def);
        if (cellSpace <= 0)
        {
            return null;
        }

        Job job = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_DispenseTank, foundCell);
        job.thingDefToCarry = sample.def;
        job.count = System.Math.Min(tank.CountStored(sample.def), cellSpace);
        return job;
    }
}
