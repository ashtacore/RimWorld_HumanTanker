using System;
using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Integrations;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Jobs;

public sealed class WorkGiver_DrawFromVat : WorkGiver_Scanner
{
    private readonly record struct DrawCandidate(Pawn VatPawn, IntVec3 DestCell, ThingDef LiquidDef, int Count);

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

        List<Pawn> slaves = map.mapPawns.SlavesOfColonySpawned;
        for (int i = 0; i < slaves.Count; i++)
        {
            if (TankUtility.HasTank(slaves[i]))
            {
                yield return slaves[i];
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
        return TryFindDrawCandidate(pawn, t, forced).HasValue;
    }

    public override Job? JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        DrawCandidate? candidate = TryFindDrawCandidate(pawn, t, forced);
        if (!candidate.HasValue)
        {
            return null;
        }

        Job job = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_DrawFromVat, candidate.Value.VatPawn, candidate.Value.DestCell);
        job.thingDefToCarry = candidate.Value.LiquidDef;
        job.count = candidate.Value.Count;
        return job;
    }

    private static DrawCandidate? TryFindDrawCandidate(Pawn pawn, Thing t, bool forced)
    {
        if (t is not Pawn vatPawn || pawn.Map == null || !vatPawn.Spawned || pawn == vatPawn || vatPawn.Dead)
        {
            return null;
        }

        if (pawn.IsPrisonerOfColony
            && (!PrisonExpandedBridge.AllowsTankWork(pawn)
                || !PrisonExpandedBridge.IsCellAllowedForPrisoner(pawn, vatPawn.Position)))
        {
            return null;
        }

        if (!TankJobGuardRules.IsVatTargetUsable(
                isSpawned: vatPawn.Spawned,
                isDead: vatPawn.Dead,
                isDrafted: vatPawn.Drafted,
                isHostileToActor: vatPawn.HostileTo(pawn),
                isInAggroMentalState: vatPawn.InAggroMentalState,
                isPrisonBreaking: PrisonBreakUtility.IsPrisonBreaking(vatPawn),
                hasTank: true))
        {
            return null;
        }

        if (!forced && (vatPawn.IsForbidden(pawn) || (pawn.IsPrisonerOfColony && vatPawn.IsForbidden(Faction.OfPlayer))))
        {
            return null;
        }

        if (vatPawn.pather != null && vatPawn.pather.MovingNow)
        {
            return null;
        }

        Hediff_HumanTank? vatTank = TankUtility.TryGetTank(vatPawn);
        if (vatTank == null || vatTank.StoredLiters <= 0f)
        {
            return null;
        }

        if (!pawn.CanReserveAndReach(vatPawn, PathEndMode.Touch, Danger.Some, ignoreOtherReservations: forced))
        {
            return null;
        }

        DrawCandidate? candidate = TryFindForChamber(pawn, vatPawn, vatTank.ChamberA, vatTank.GetStoreSettingsForChamber(0), forced);
        if (candidate.HasValue)
        {
            return candidate;
        }

        if (vatTank.IsDualTank)
        {
            return TryFindForChamber(pawn, vatPawn, vatTank.ChamberB, vatTank.GetStoreSettingsForChamber(1), forced);
        }

        return null;
    }

    private static DrawCandidate? TryFindForChamber(
        Pawn pawn,
        Pawn vatPawn,
        ThingOwner<Thing> chamber,
        StorageSettings chamberSettings,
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

        int carrySpace = pawn.carryTracker.AvailableStackSpace(sample.def);
        if (carrySpace <= 0)
        {
            return null;
        }

        StoragePriority sourcePriority = chamberSettings.AllowedToAccept(sample.def)
            ? chamberSettings.Priority
            : StoragePriority.Unstored;

        Faction expectedFaction = pawn.IsPrisonerOfColony ? Faction.OfPlayer : pawn.Faction;
        if (!PrisonExpandedBridge.TryFindBestBetterStoreCell(
                sample,
                pawn,
                pawn.Map,
                sourcePriority,
                expectedFaction,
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
                samePawn: false,
                sourceHasTank: true,
                sourceIsDead: false,
                sourceIsHostile: false,
                sourceIsActivelyMoving: false,
                sourcePriority: (int)sourcePriority,
                destinationPriority: destPriority))
        {
            return null;
        }

        if (!pawn.CanReserveAndReach(destCell, PathEndMode.ClosestTouch, Danger.Some, ignoreOtherReservations: forced))
        {
            return null;
        }

        int chamberStored = CountDefInOwner(chamber, sample.def);
        int cellSpace = destCell.GetItemStackSpaceLeftFor(pawn.Map, sample.def);
        int count = Math.Min(Math.Min(chamberStored, cellSpace), carrySpace);
        if (count <= 0)
        {
            return null;
        }

        return new DrawCandidate(vatPawn, destCell, sample.def, count);
    }

    private static int CountDefInOwner(ThingOwner<Thing> chamber, ThingDef def)
    {
        int total = 0;
        for (int i = 0; i < chamber.Count; i++)
        {
            if (chamber[i] != null && !chamber[i].Destroyed && chamber[i].def == def)
            {
                total += chamber[i].stackCount;
            }
        }

        return total;
    }
}
