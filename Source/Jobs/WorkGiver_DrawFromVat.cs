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

    public override bool ShouldSkip(Pawn pawn, bool forced = false)
    {
        return pawn.IsPrisonerOfColony && !PrisonExpandedBridge.AllowsTankWork(pawn);
    }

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

        DrawCandidate? candidate = TryFindForChamber(pawn, vatPawn, vatTank, vatTank.ChamberA, vatTank.GetStoreSettingsForChamber(0), forced);
        if (candidate.HasValue)
        {
            return candidate;
        }

        if (vatTank.IsDualTank)
        {
            return TryFindForChamber(pawn, vatPawn, vatTank, vatTank.ChamberB, vatTank.GetStoreSettingsForChamber(1), forced);
        }

        return null;
    }

    private static DrawCandidate? TryFindForChamber(
        Pawn pawn,
        Pawn vatPawn,
        Hediff_HumanTank vatTank,
        ThingOwner<Thing> chamber,
        StorageSettings chamberSettings,
        bool forced)
    {
        Faction expectedFaction = pawn.IsPrisonerOfColony ? Faction.OfPlayer : pawn.Faction;
        bool allowRotten = vatPawn.Downed;
        Thing? failedFresh = null;
        Thing? failedRotten = null;

        for (int i = 0; i < chamber.Count; i++)
        {
            Thing sample = chamber[i];
            if (sample == null || sample.Destroyed || sample.stackCount <= 0)
            {
                continue;
            }

            RotStage rotStage = RottableUtility.GetRotStage(sample);
            bool sampleIsRotten = rotStage != RotStage.Fresh;

            // Mobile tanker pawns handle dumping their own rotten contents via WorkGiver_DispenseTank;
            // other pawns only draw rotten fluid out of incapacitated/downed living vats.
            if (!allowRotten && sampleIsRotten)
            {
                continue;
            }

            if (ChamberProbeUtility.MatchesPreviousProbe(sampleIsRotten ? failedRotten : failedFresh, sample, rotStage))
            {
                continue;
            }

            int carrySpace = pawn.carryTracker.AvailableStackSpace(sample.def);
            if (carrySpace <= 0)
            {
                if (sampleIsRotten) failedRotten = sample; else failedFresh = sample;
                continue;
            }

            StoragePriority sourcePriority = chamberSettings.AllowedToAccept(sample)
                ? chamberSettings.Priority
                : StoragePriority.Unstored;

            if (!PrisonExpandedBridge.TryFindBestBetterStoreCell(
                    sample,
                    pawn,
                    pawn.Map,
                    sourcePriority,
                    expectedFaction,
                    out IntVec3 destCell,
                    needAccurateResult: true))
            {
                if (sampleIsRotten) failedRotten = sample; else failedFresh = sample;
                continue;
            }

            if (!destCell.IsValid)
            {
                if (sampleIsRotten) failedRotten = sample; else failedFresh = sample;
                continue;
            }

            SlotGroup? destGroup = destCell.GetSlotGroup(pawn.Map);
            if (destGroup == null)
            {
                if (sampleIsRotten) failedRotten = sample; else failedFresh = sample;
                continue;
            }

            int destPriority = (int)destGroup.Settings.Priority;
            if (!LivingVatRules.CanDrawFromLivingVat(
                    samePawn: false,
                    sourceHasTank: true,
                    sourceIsDead: false,
                    sourceIsHostile: false,
                    sourceIsActivelyMoving: false,
                    sourcePriority: (int)sourcePriority,
                    destinationPriority: destPriority,
                    sampleIsRotten: sampleIsRotten,
                    sourceIsDowned: vatPawn.Downed))
            {
                if (sampleIsRotten) failedRotten = sample; else failedFresh = sample;
                continue;
            }

            if (!pawn.CanReserveAndReach(destCell, PathEndMode.ClosestTouch, Danger.Some, ignoreOtherReservations: forced))
            {
                if (sampleIsRotten) failedRotten = sample; else failedFresh = sample;
                continue;
            }

            int extractable = vatTank.CountExtractableForPriority(
                sample.def,
                destGroup.Settings.Priority,
                destGroup.Settings,
                allowRotten: allowRotten);
            int cellSpace = destCell.GetItemStackSpaceLeftFor(pawn.Map, sample.def);
            int count = Math.Min(Math.Min(extractable, cellSpace), carrySpace);
            if (count <= 0)
            {
                if (sampleIsRotten) failedRotten = sample; else failedFresh = sample;
                continue;
            }

            return new DrawCandidate(vatPawn, destCell, sample.def, count);
        }

        return null;
    }
}
