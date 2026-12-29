using System;
using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Jobs;

public sealed class WorkGiver_DrawFromVat : WorkGiver_Scanner
{
    public override PathEndMode PathEndMode => PathEndMode.Touch;

    public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
    {
        Map? map = pawn.Map;
        if (map == null)
        {
            yield break;
        }

        List<Pawn> colonists = map.mapPawns.FreeColonistsSpawned;
        for (int i = 0; i < colonists.Count; i++)
        {
            if (TankUtility.HasTank(colonists[i]))
            {
                yield return colonists[i];
            }
        }

        List<Pawn> prisoners = map.mapPawns.PrisonersOfColonySpawned;
        for (int i = 0; i < prisoners.Count; i++)
        {
            if (TankUtility.HasTank(prisoners[i]))
            {
                yield return prisoners[i];
            }
        }
    }

    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        return TryBuildJob(pawn, t, forced) != null;
    }

    public override Job? JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        return TryBuildJob(pawn, t, forced);
    }

    private static Job? TryBuildJob(Pawn pawn, Thing t, bool forced)
    {
        if (t is not Pawn vatPawn || pawn.Map == null || !vatPawn.Spawned)
        {
            return null;
        }

        Hediff_HumanTank? vatTank = TankUtility.TryGetTank(vatPawn);
        if (vatTank == null || vatTank.StoredLiters <= 0f)
        {
            return null;
        }

        bool isMoving = vatPawn.pather != null && vatPawn.pather.MovingNow;
        bool isHostile = vatPawn.HostileTo(pawn);

        Job? job = TryFindDrawForChamber(pawn, vatPawn, vatTank, vatTank.ChamberA, vatTank.GetStoreSettingsForChamber(0), isMoving, isHostile, forced);
        if (job != null)
        {
            return job;
        }

        if (vatTank.IsDualTank)
        {
            return TryFindDrawForChamber(pawn, vatPawn, vatTank, vatTank.ChamberB, vatTank.GetStoreSettingsForChamber(1), isMoving, isHostile, forced);
        }

        return null;
    }

    private static Job? TryFindDrawForChamber(
        Pawn pawn,
        Pawn vatPawn,
        Hediff_HumanTank vatTank,
        ThingOwner<Thing> chamber,
        StorageSettings chamberSettings,
        bool isMoving,
        bool isHostile,
        bool forced)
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

        StoragePriority sourcePriority = chamberSettings.AllowedToAccept(sample.def)
            ? chamberSettings.Priority
            : StoragePriority.Unstored;

        if (!StoreUtility.TryFindBestBetterStoreCellFor(
                sample,
                pawn,
                pawn.Map,
                sourcePriority,
                pawn.Faction,
                out IntVec3 destCell,
                needAccurateResult: true))
        {
            return null;
        }

        if (!destCell.IsValid)
        {
            return null;
        }

        SlotGroup? destGroup = destCell.GetSlotGroup(pawn.Map);
        int destPriority = destGroup != null ? (int)destGroup.Settings.Priority : (int)StoragePriority.Unstored;

        if (!LivingVatRules.CanDrawFromLivingVat(
                samePawn: pawn == vatPawn,
                sourceHasTank: true,
                sourceIsDead: vatPawn.Dead,
                sourceIsHostile: isHostile,
                sourceIsActivelyMoving: isMoving,
                sourcePriority: (int)sourcePriority,
                destinationPriority: destPriority))
        {
            return null;
        }

        if (!pawn.CanReserveAndReach(vatPawn, PathEndMode.Touch, Danger.Some, ignoreOtherReservations: forced)
            || !pawn.CanReserveAndReach(destCell, PathEndMode.ClosestTouch, Danger.Some, ignoreOtherReservations: forced))
        {
            return null;
        }

        int cellSpace = destCell.GetItemStackSpaceLeftFor(pawn.Map, sample.def);
        int carrySpace = pawn.carryTracker.MaxStackSpaceEver(sample.def);
        int count = Math.Min(Math.Min(vatTank.CountStored(sample.def), cellSpace), carrySpace);
        if (count <= 0)
        {
            return null;
        }

        Job job = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_DrawFromVat, vatPawn, destCell);
        job.thingDefToCarry = sample.def;
        job.count = count;
        return job;
    }
}
