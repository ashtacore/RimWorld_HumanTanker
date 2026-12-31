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
        Faction expectedFaction = pawn.IsPrisonerOfColony ? Faction.OfPlayer : pawn.Faction;
        for (int i = 0; i < chamber.Count; i++)
        {
            Thing sample = chamber[i];
            if (sample == null || sample.Destroyed || sample.stackCount <= 0)
            {
                continue;
            }

            // Use Thing overload so rotten items rejected by the tank's own filter drop to Unstored
            // and the tanker pawn automatically dumps them into a rotten-accepting stockpile.
            StoragePriority effectivePriority = chamberSettings.AllowedToAccept(sample)
                ? chamberSettings.Priority
                : StoragePriority.Unstored;

            if (!PrisonExpandedBridge.TryFindBestBetterStoreCell(
                    sample,
                    pawn,
                    pawn.Map,
                    effectivePriority,
                    expectedFaction,
                    out IntVec3 foundCell,
                    needAccurateResult: true))
            {
                continue;
            }

            if (!foundCell.IsValid || !pawn.CanReserveAndReach(foundCell, PathEndMode.ClosestTouch, Danger.Some))
            {
                continue;
            }

            SlotGroup? destGroup = foundCell.GetSlotGroup(pawn.Map);
            if (destGroup == null)
            {
                continue;
            }

            int extractable = tank.CountExtractableForPriority(
                sample.def,
                destGroup.Settings.Priority,
                destGroup.Settings,
                allowRotten: true);
            int cellSpace = foundCell.GetItemStackSpaceLeftFor(pawn.Map, sample.def);
            int count = System.Math.Min(extractable, cellSpace);
            if (count <= 0)
            {
                continue;
            }

            Job job = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_DispenseTank, foundCell);
            job.thingDefToCarry = sample.def;
            job.count = count;
            return job;
        }

        return null;
    }
}
