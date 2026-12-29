using System;
using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Jobs;

public sealed class JobDriver_DrawFromVat : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed)
            && pawn.Reserve(TargetB, job, 1, -1, null, errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOn(() => !TargetB.Cell.IsValid || pawn.Map == null);

        Toil gotoVat = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch)
            .FailOnDespawnedOrNull(TargetIndex.A)
            .FailOn(() => TargetA.Thing is not Pawn vatPawn || vatPawn.Dead || TankUtility.TryGetTank(vatPawn) == null);

        Toil waitDraw = ToilMaker.MakeToil("WaitDrawFromLivingVat");
        waitDraw.defaultCompleteMode = ToilCompleteMode.Delay;
        waitDraw.defaultDuration = BulkHaulPlanner.MinTransferTicks;
        waitDraw.FailOnDespawnedOrNull(TargetIndex.A);
        waitDraw.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        waitDraw.FailOn(() => TargetA.Thing is not Pawn vatPawn || vatPawn.Dead || TankUtility.TryGetTank(vatPawn) == null);
        waitDraw.initAction = () =>
        {
            Pawn? vatPawn = TargetA.Thing as Pawn;
            Hediff_HumanTank? vatTank = TankUtility.TryGetTank(vatPawn);
            ThingDef? targetDef = job.thingDefToCarry;
            StoragePriority destPriority = GetDestinationPriority();
            if (vatTank == null || targetDef == null || vatTank.CountExtractableForPriority(targetDef, destPriority) <= 0)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int takeCount = Math.Min(
                job.count > 0 ? job.count : targetDef.stackLimit,
                vatTank.CountExtractableForPriority(targetDef, destPriority));
            float liters = takeCount * TankMath.ComputeUnitLiters(targetDef.BaseMass);
            int duration = BulkHaulPlanner.ComputeTransferDurationTicks(liters, isPlumbingSourceOrDest: true);
            waitDraw.defaultDuration = duration;
            ticksLeftThisToil = duration;
        };
        waitDraw.WithProgressBarToilDelay(TargetIndex.A);

        Toil applyDraw = ToilMaker.MakeToil("ApplyDrawFromLivingVat");
        applyDraw.defaultCompleteMode = ToilCompleteMode.Instant;
        applyDraw.initAction = () =>
        {
            Pawn? vatPawn = TargetA.Thing as Pawn;
            Hediff_HumanTank? vatTank = TankUtility.TryGetTank(vatPawn);
            ThingDef? targetDef = job.thingDefToCarry;
            if (vatPawn == null || vatPawn.Dead || !vatPawn.Spawned || vatTank == null || targetDef == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int availCarry = pawn.carryTracker.AvailableStackSpace(targetDef);
            if (availCarry <= 0)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            StoragePriority destPriority = GetDestinationPriority();
            int availableInVat = vatTank.CountExtractableForPriority(targetDef, destPriority);
            int requested = job.count > 0 ? Math.Min(job.count, availCarry) : availCarry;
            int toExtract = Math.Min(requested, availableInVat);
            if (toExtract <= 0 || !vatTank.TryExtractLiquidForDestinationPriority(targetDef, toExtract, destPriority, out Thing? extracted) || extracted == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int extractedCount = extracted.stackCount;
            int taken = pawn.carryTracker.TryStartCarry(extracted, extractedCount);
            if (taken < extractedCount && !extracted.Destroyed && extracted.stackCount > 0 && extracted.holdingOwner == null)
            {
                vatTank.TryAddLiquid(extracted);
                if (!extracted.Destroyed && extracted.stackCount > 0 && extracted.holdingOwner == null && pawn.Map != null)
                {
                    GenPlace.TryPlaceThing(extracted, vatPawn.Position, pawn.Map, ThingPlaceMode.Near);
                }
            }

            if (taken <= 0 || pawn.carryTracker.CarriedThing == null)
            {
                EndJobWith(JobCondition.Incompletable);
            }
        };

        Toil gotoDest = Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.ClosestTouch);
        Toil placeHauled = Toils_Haul.PlaceHauledThingInCell(TargetIndex.B, gotoDest, storageMode: true);

        yield return gotoVat;
        yield return waitDraw;
        yield return applyDraw;
        yield return gotoDest;
        yield return placeHauled;
    }

    private StoragePriority GetDestinationPriority()
    {
        Map? map = pawn.Map;
        if (map == null || !TargetB.Cell.IsValid)
        {
            return StoragePriority.Unstored;
        }

        SlotGroup? group = TargetB.Cell.GetSlotGroup(map);
        return group != null ? group.Settings.Priority : StoragePriority.Unstored;
    }
}
