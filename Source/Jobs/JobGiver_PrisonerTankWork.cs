using System;
using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Integrations;
using HumanTanker.Mod;
using HumanTanker.Storage;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Jobs;

/// <summary>
/// Gives tanker prisoners top-priority fill/dispense jobs right after SatisfyingNeeds.
/// Always checks pawn.CanReach(..., Danger.Some) so Prisoner Realism's DoorAccessIndex rules
/// are respected with zero fail-loops, and never mutates Pawn_WorkSettings or door access.
/// </summary>
public sealed class JobGiver_PrisonerTankWork : ThinkNode_JobGiver
{
    private bool _loggedErrorOnce;

    protected override Job? TryGiveJob(Pawn pawn)
    {
        try
        {
            if (pawn == null || pawn.Map == null || !pawn.Spawned)
            {
                return null;
            }

            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (!PrisonerTankWorkRules.CanPrisonerDoTankWork(
                    isPrisonerOfColony: pawn.IsPrisonerOfColony,
                    isOnPlayerHomeMap: pawn.Map.IsPlayerHome,
                    isReleased: pawn.guest?.Released == true,
                    hasTank: tank != null,
                    isDead: pawn.Dead,
                    isDowned: pawn.Downed,
                    inMentalState: pawn.InMentalState,
                    isPrisonBreaking: PrisonBreakUtility.IsPrisonBreaking(pawn),
                    shouldSeekMedicalRest: HealthAIUtility.ShouldSeekMedicalRest(pawn),
                    isAwake: pawn.Awake(),
                    capableOfManipulation: pawn.health?.capacities?.CapableOf(PawnCapacityDefOf.Manipulation) == true))
            {
                return null;
            }

            if (tank == null || !PrisonExpandedBridge.AllowsTankWork(pawn))
            {
                return null;
            }

            // 1. Try dispensing into a higher-priority reachable colony storage cell first
            if (tank.StoredLiters > 0f)
            {
                Job? dispenseJob = TryMakeDispenseJob(pawn, tank);
                if (dispenseJob != null)
                {
                    return dispenseJob;
                }
            }

            // 2. Try filling from reachable allowed liquid stacks (respecting door/cell reachability)
            if (tank.RemainingEffectiveCapacityLiters >= TankMath.MinUnitLiters)
            {
                return TryMakeFillJob(pawn, tank);
            }

            return null;
        }
        catch (Exception ex)
        {
            if (!_loggedErrorOnce)
            {
                _loggedErrorOnce = true;
                HumanTankerLog.Error($"JobGiver_PrisonerTankWork failed safely (suppressing further repeats): {ex}");
            }

            return null;
        }
    }

    private static Job? TryMakeDispenseJob(Pawn pawn, Hediff_HumanTank tank)
    {
        Job? job = TryMakeDispenseForChamber(pawn, tank, tank.ChamberA, tank.GetStoreSettingsForChamber(0));
        if (job != null)
        {
            return job;
        }

        if (tank.IsDualTank)
        {
            return TryMakeDispenseForChamber(pawn, tank, tank.ChamberB, tank.GetStoreSettingsForChamber(1));
        }

        return null;
    }

    private static Job? TryMakeDispenseForChamber(
        Pawn pawn,
        Hediff_HumanTank tank,
        ThingOwner<Thing> chamber,
        StorageSettings settings)
    {
        if (chamber.Count == 0 || pawn.Map == null)
        {
            return null;
        }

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
            if (ChamberProbeUtility.MatchesPreviousProbe(sampleIsRotten ? failedRotten : failedFresh, sample, rotStage))
            {
                continue;
            }

            StoragePriority effectivePriority = settings.AllowedToAccept(sample)
                ? settings.Priority
                : StoragePriority.Unstored;

            if (!PrisonExpandedBridge.TryFindBestBetterStoreCell(
                    sample,
                    pawn,
                    pawn.Map,
                    effectivePriority,
                    Faction.OfPlayer,
                    out IntVec3 foundCell,
                    needAccurateResult: true))
            {
                if (sampleIsRotten) failedRotten = sample; else failedFresh = sample;
                continue;
            }

            if (!foundCell.IsValid
                || foundCell.IsForbidden(pawn)
                || foundCell.ContainsStaticFire(pawn.Map)
                || !pawn.CanReserveAndReach(foundCell, PathEndMode.ClosestTouch, Danger.Some))
            {
                if (sampleIsRotten) failedRotten = sample; else failedFresh = sample;
                continue;
            }

            SlotGroup? destGroup = foundCell.GetSlotGroup(pawn.Map);
            if (destGroup == null)
            {
                if (sampleIsRotten) failedRotten = sample; else failedFresh = sample;
                continue;
            }

            int extractable = tank.CountExtractableForPriority(
                sample.def,
                destGroup.Settings.Priority,
                destGroup.Settings,
                allowRotten: true);
            int cellSpace = foundCell.GetItemStackSpaceLeftFor(pawn.Map, sample.def);
            int count = Math.Min(extractable, cellSpace);
            if (count <= 0)
            {
                if (sampleIsRotten) failedRotten = sample; else failedFresh = sample;
                continue;
            }

            Job job = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_DispenseTank, foundCell);
            job.thingDefToCarry = sample.def;
            job.count = count;
            return job;
        }

        return null;
    }

    private static Job? TryMakeFillJob(Pawn pawn, Hediff_HumanTank tank)
    {
        Map? map = pawn.Map;
        if (map == null)
        {
            return null;
        }

        IReadOnlyList<ThingDef> liquidDefs = LiquidCatalog.LiquidDefs;
        PrisonExpandedSectorContext sectorCtx = PrisonExpandedBridge.GetSectorContext(pawn);
        Thing? bestFirst = null;
        float bestDistSq = float.MaxValue;
        IntVec3 pawnPos = pawn.Position;

        for (int d = 0; d < liquidDefs.Count; d++)
        {
            ThingDef liquidDef = liquidDefs[d];
            if (!tank.AllowsLiquid(liquidDef))
            {
                continue;
            }

            List<Thing> stacks = map.listerThings.ThingsOfDef(liquidDef);
            for (int i = 0; i < stacks.Count; i++)
            {
                Thing t = stacks[i];
                if (t == null || t.Destroyed || !t.Spawned || t.IsBurning() || t.IsForbidden(Faction.OfPlayer) || t.IsForbidden(pawn))
                {
                    continue;
                }

                if (!PrisonExpandedBridge.IsCellAllowed(in sectorCtx, t.Position))
                {
                    continue;
                }

                if (tank.EstimateCanAddCount(t, t.stackCount) <= 0)
                {
                    continue;
                }

                float distSq = (t.Position - pawnPos).LengthHorizontalSquared;
                if (distSq >= bestDistSq)
                {
                    continue;
                }

                if (!pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some))
                {
                    continue;
                }

                if (!ShouldPrisonerPullStack(pawn, tank, t))
                {
                    continue;
                }

                bestDistSq = distSq;
                bestFirst = t;
            }
        }

        if (bestFirst == null)
        {
            return null;
        }

        Job job = JobMaker.MakeJob(HumanTankerJobDefOf.HumanTanker_FillTank, bestFirst);
        int maxForDef = tank.EstimateCanAddCount(bestFirst, int.MaxValue);
        int firstTake = Math.Min(bestFirst.stackCount, maxForDef);
        int remainingUnits = Math.Max(0, maxForDef - firstTake);
        float remainingLiters = remainingUnits * TankMath.ComputeUnitLiters(bestFirst.def.BaseMass);

        if (remainingLiters >= TankMath.MinUnitLiters)
        {
            List<Thing> sameDef = map.listerThings.ThingsOfDef(bestFirst.def);
            List<HaulSourceCandidate> candidates = new();
            List<Thing> candidateThings = new();
            IntVec3 origin = bestFirst.Position;

            for (int i = 0; i < sameDef.Count; i++)
            {
                Thing other = sameDef[i];
                if (other == bestFirst
                    || other.Destroyed
                    || !other.Spawned
                    || other.IsBurning()
                    || other.IsForbidden(Faction.OfPlayer)
                    || other.IsForbidden(pawn)
                    || !PrisonExpandedBridge.IsCellAllowed(in sectorCtx, other.Position)
                    || tank.EstimateCanAddCount(other, 1) <= 0)
                {
                    continue;
                }

                if (!pawn.CanReserveAndReach(other, PathEndMode.ClosestTouch, Danger.Some)
                    || !ShouldPrisonerPullStack(pawn, tank, other))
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

            List<int> selected = BulkHaulPlanner.PlanBulkHaulIndices(remainingLiters, candidates);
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

    private static bool ShouldPrisonerPullStack(Pawn pawn, Hediff_HumanTank tank, Thing stack)
    {
        StoragePriority currentPriority = StoreUtility.CurrentStoragePriorityOf(stack);
        StoragePriority targetChamberPriority = tank.GetEffectivePriorityForThing(stack);
        if (currentPriority < targetChamberPriority)
        {
            return true;
        }

        return pawn.Map != null
            && PrisonExpandedBridge.TryFindBestBetterStoreCell(
                stack,
                pawn,
                pawn.Map,
                currentPriority,
                Faction.OfPlayer,
                out IntVec3 betterCell,
                needAccurateResult: false)
            && betterCell.IsValid
            && !betterCell.IsForbidden(pawn)
            && !betterCell.ContainsStaticFire(pawn.Map)
            && pawn.CanReach(betterCell, PathEndMode.ClosestTouch, Danger.Some);
    }
}
