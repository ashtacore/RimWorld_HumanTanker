using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using Verse;
using Verse.AI;

namespace HumanTanker.Jobs;

public sealed class JobDriver_FillTank : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        if (TargetA.HasThing && !pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed))
        {
            return false;
        }

        if (job.targetQueueA != null)
        {
            for (int i = 0; i < job.targetQueueA.Count; i++)
            {
                LocalTargetInfo target = job.targetQueueA[i];
                if (target.HasThing && !pawn.Reserve(target, job, 1, -1, null, errorOnFailed: false))
                {
                    job.targetQueueA.RemoveAt(i);
                    i--;
                }
            }
        }

        return true;
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOn(() => TankUtility.TryGetTank(pawn) == null);

        Toil extractNext = ToilMaker.MakeToil("ExtractNextTankFillTarget");
        extractNext.initAction = () =>
        {
            if (TargetA.HasThing && !TargetA.Thing.Destroyed && TargetA.Thing.Spawned)
            {
                return;
            }

            if (job.targetQueueA != null && job.targetQueueA.Count > 0)
            {
                job.SetTarget(TargetIndex.A, job.targetQueueA[0]);
                job.targetQueueA.RemoveAt(0);
            }
            else
            {
                EndJobWith(JobCondition.Succeeded);
            }
        };

        Toil gotoTarget = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch)
            .FailOnDespawnedNullOrForbidden(TargetIndex.A);

        Toil pumpIn = ToilMaker.MakeToil("PumpIntoTank");
        pumpIn.defaultCompleteMode = ToilCompleteMode.Delay;
        pumpIn.initAction = () =>
        {
            Thing? thing = TargetA.Thing;
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (thing == null || tank == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int canFit = tank.EstimateCanAddCount(thing.def, thing.stackCount);
            float liters = canFit * TankMath.ComputeUnitLiters(thing.def.BaseMass);
            ticksLeftThisToil = BulkHaulPlanner.ComputeTransferDurationTicks(liters, isPlumbingSourceOrDest: false);
        };
        pumpIn.WithProgressBarToilDelay(TargetIndex.A);
        pumpIn.AddFinishAction(() =>
        {
            Thing? thing = TargetA.Thing;
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (thing != null && !thing.Destroyed && tank != null)
            {
                tank.TryAddLiquid(thing);
            }

            job.SetTarget(TargetIndex.A, LocalTargetInfo.Invalid);
        });

        Toil jumpIfMore = ToilMaker.MakeToil("CheckMoreFillTargets");
        jumpIfMore.initAction = () =>
        {
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (tank != null && job.targetQueueA != null && job.targetQueueA.Count > 0 && tank.RemainingEffectiveCapacityLiters >= TankMath.MinUnitLiters)
            {
                JumpToToil(extractNext);
            }
        };

        yield return extractNext;
        yield return gotoTarget;
        yield return pumpIn;
        yield return jumpIfMore;
    }
}
