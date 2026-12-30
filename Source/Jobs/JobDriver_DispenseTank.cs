using System;
using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Integrations;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Jobs;

public sealed class JobDriver_DispenseTank : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOn(() => TankUtility.TryGetTank(pawn) == null);
        this.FailOn(() => !TargetA.Cell.IsValid || pawn.Map == null);
        this.FailOn(() => pawn.IsPrisonerOfColony && pawn.IsHashIntervalTick(30) && !PrisonExpandedBridge.AllowsTankWork(pawn));

        Toil gotoCell = Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.ClosestTouch)
            .FailOn(IsDispenseDestinationInvalid);

        Toil waitDispense = ToilMaker.MakeToil("WaitDispenseFromTank");
        waitDispense.defaultCompleteMode = ToilCompleteMode.Delay;
        waitDispense.defaultDuration = BulkHaulPlanner.MinTransferTicks;
        waitDispense.FailOnCannotTouch(TargetIndex.A, PathEndMode.ClosestTouch);
        waitDispense.FailOn(IsDispenseDestinationInvalid);
        waitDispense.initAction = () =>
        {
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            ThingDef? targetDef = job.thingDefToCarry ?? tank?.GetFirstDispenseCandidateDef(pawn.Map, TargetA.Cell);
            if (tank == null || targetDef == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int available = ComputeDispenseCount(tank, targetDef, pawn.Map, TargetA.Cell, job.count);
            if (available <= 0)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            float liters = available * TankMath.ComputeUnitLiters(targetDef.BaseMass);
            int duration = BulkHaulPlanner.ComputeTransferDurationTicks(liters, isPlumbingSourceOrDest: false);
            waitDispense.defaultDuration = duration;
            ticksLeftThisToil = duration;
        };
        waitDispense.WithProgressBarToilDelay(TargetIndex.A);

        Toil applyDispense = ToilMaker.MakeToil("ApplyDispenseFromTank");
        applyDispense.defaultCompleteMode = ToilCompleteMode.Instant;
        applyDispense.initAction = () =>
        {
            if (IsDispenseDestinationInvalid())
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            Map? map = pawn.Map;
            if (tank == null || map == null)
            {
                return;
            }

            ThingDef? targetDef = job.thingDefToCarry ?? tank.GetFirstDispenseCandidateDef(map, TargetA.Cell);
            if (targetDef == null)
            {
                return;
            }

            int remaining = ComputeDispenseCount(tank, targetDef, map, TargetA.Cell, job.count);
            StoragePriority destPriority = GetCellPriority(map, TargetA.Cell, targetDef);
            while (remaining > 0)
            {
                int batch = Math.Min(remaining, targetDef.stackLimit);
                if (!tank.TryExtractLiquidForDestinationPriority(targetDef, batch, destPriority, out Thing? extracted) || extracted == null)
                {
                    break;
                }

                int extractedCount = extracted.stackCount;
                if (!GenPlace.TryPlaceThing(extracted, TargetA.Cell, map, ThingPlaceMode.Direct))
                {
                    if (tank.TryAddLiquid(extracted) < extractedCount && !extracted.Destroyed && extracted.stackCount > 0 && extracted.holdingOwner == null)
                    {
                        GenPlace.TryPlaceThing(extracted, pawn.Position, map, ThingPlaceMode.Near);
                    }

                    break;
                }

                remaining -= extractedCount;
            }
        };

        yield return gotoCell;
        yield return waitDispense;
        yield return applyDispense;
    }

    private bool IsDispenseDestinationInvalid()
    {
        Map? map = pawn.Map;
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (map == null || tank == null || !TargetA.Cell.IsValid)
        {
            return true;
        }

        ThingDef? targetDef = job.thingDefToCarry ?? tank.GetFirstDispenseCandidateDef(map, TargetA.Cell);
        if (targetDef == null)
        {
            return true;
        }

        bool forbidden = TargetA.Cell.IsForbidden(pawn)
            || (pawn.IsPrisonerOfColony && !PrisonExpandedBridge.IsCellAllowedForPrisoner(pawn, TargetA.Cell));
        StoragePriority destPriority = GetCellPriority(map, TargetA.Cell, targetDef);
        int available = ComputeDispenseCount(tank, targetDef, map, TargetA.Cell, job.count, destPriority);

        return !TankJobGuardRules.IsDispenseDestinationValidMidJob(
            cellIsValid: TargetA.Cell.IsValid,
            isForbiddenForActor: forbidden,
            hasStaticFire: TargetA.Cell.ContainsStaticFire(map),
            destinationAcceptsFluid: destPriority != StoragePriority.Unstored && !HasStorageBlockerAt(TargetA.Cell, map),
            dispenseUnitsAvailable: available);
    }

    private int ComputeDispenseCount(Hediff_HumanTank tank, ThingDef def, Map map, IntVec3 cell, int jobCount)
    {
        return ComputeDispenseCount(tank, def, map, cell, jobCount, GetCellPriority(map, cell, def));
    }

    private static int ComputeDispenseCount(
        Hediff_HumanTank tank,
        ThingDef def,
        Map map,
        IntVec3 cell,
        int jobCount,
        StoragePriority destPriority)
    {
        if (destPriority == StoragePriority.Unstored)
        {
            return 0;
        }

        int stored = tank.CountExtractableForPriority(def, destPriority);
        if (stored <= 0)
        {
            return 0;
        }

        int cap = jobCount > 0 ? Math.Min(stored, jobCount) : stored;
        int cellSpace = cell.GetItemStackSpaceLeftFor(map, def);
        return Math.Min(cap, Math.Max(0, cellSpace));
    }

    private StoragePriority GetCellPriority(Map map, IntVec3 cell, ThingDef def)
    {
        SlotGroup? group = cell.GetSlotGroup(map);
        if (group == null || group.parent == null || !group.parent.HaulDestinationEnabled)
        {
            return StoragePriority.Unstored;
        }

        Faction expectedFaction = pawn.IsPrisonerOfColony ? Faction.OfPlayer : pawn.Faction;
        if (group.parent is Thing parentThing && parentThing.Faction != expectedFaction)
        {
            return StoragePriority.Unstored;
        }

        if (!group.Settings.AllowedToAccept(def))
        {
            return StoragePriority.Unstored;
        }

        if (def.HasComp(typeof(CompRottable)) && !group.Settings.filter.Allows(SpecialThingFilterDefOf.AllowFresh))
        {
            return StoragePriority.Unstored;
        }

        return group.Settings.Priority;
    }

    private static bool HasStorageBlockerAt(IntVec3 cell, Map map)
    {
        List<Thing> things = map.thingGrid.ThingsListAt(cell);
        for (int i = 0; i < things.Count; i++)
        {
            Thing existing = things[i];
            if (existing.def.EverStorable(false))
            {
                continue;
            }

            if (existing.def.entityDefToBuild != null
                && existing.def.entityDefToBuild.passability != Traversability.Standable)
            {
                return true;
            }

            if (existing.def.surfaceType == SurfaceType.None
                && existing.def.passability != Traversability.Standable)
            {
                return true;
            }
        }

        return false;
    }
}
