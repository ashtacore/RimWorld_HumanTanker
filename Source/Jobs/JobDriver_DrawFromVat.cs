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
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => TargetA.Thing is not Pawn vatPawn || vatPawn.Dead || TankUtility.TryGetTank(vatPawn) == null);
        this.FailOn(() => !TargetB.Cell.IsValid || pawn.Map == null);

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil waitDraw = ToilMaker.MakeToil("WaitDrawFromLivingVat");
        waitDraw.defaultCompleteMode = ToilCompleteMode.Delay;
        waitDraw.defaultDuration = BulkHaulPlanner.MinTransferTicks;
        waitDraw.FailOnDespawnedOrNull(TargetIndex.A);
        waitDraw.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        waitDraw.initAction = () =>
        {
            Pawn? vatPawn = TargetA.Thing as Pawn;
            Hediff_HumanTank? vatTank = TankUtility.TryGetTank(vatPawn);
            ThingDef? targetDef = job.thingDefToCarry;
            if (vatTank == null || targetDef == null || vatTank.CountStored(targetDef) <= 0)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int takeCount = Math.Min(job.count > 0 ? job.count : targetDef.stackLimit, vatTank.CountStored(targetDef));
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

            int carryLimit = Math.Min(targetDef.stackLimit, pawn.carryTracker.MaxStackSpaceEver(targetDef));
            int toExtract = Math.Min(Math.Min(job.count > 0 ? job.count : carryLimit, carryLimit), vatTank.CountStored(targetDef));
            if (toExtract <= 0 || !vatTank.TryExtractLiquid(targetDef, toExtract, out Thing? extracted) || extracted == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int taken = pawn.carryTracker.TryStartCarry(extracted, extracted.stackCount);
            if (taken <= 0 && !extracted.Destroyed)
            {
                if (vatTank.TryAddLiquid(extracted) < extracted.stackCount && !extracted.Destroyed && extracted.holdingOwner == null && pawn.Map != null)
                {
                    GenPlace.TryPlaceThing(extracted, vatPawn.Position, pawn.Map, ThingPlaceMode.Near);
                }

                EndJobWith(JobCondition.Incompletable);
            }
        };

        yield return waitDraw;
        yield return applyDraw;
        yield return Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.ClosestTouch);
        yield return Toils_Haul.PlaceHauledThingInCell(TargetIndex.B, null, storageMode: true);
    }
}
