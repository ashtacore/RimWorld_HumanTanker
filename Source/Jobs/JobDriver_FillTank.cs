using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using RimWorld;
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

        Toil waitPump = ToilMaker.MakeToil("WaitPumpIntoTank");
        waitPump.defaultCompleteMode = ToilCompleteMode.Delay;
        waitPump.defaultDuration = BulkHaulPlanner.MinTransferTicks;
        waitPump.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        waitPump.FailOnCannotTouch(TargetIndex.A, PathEndMode.ClosestTouch);
        waitPump.initAction = () =>
        {
            Thing? thing = TargetA.Thing;
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (thing == null || thing.Destroyed || !thing.Spawned || IsThingForbiddenForActor(thing) || tank == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int canFit = tank.EstimateCanAddCount(thing.def, thing.stackCount);
            if (canFit <= 0)
            {
                EndJobWith(JobCondition.Succeeded);
                return;
            }

            float liters = canFit * TankMath.ComputeUnitLiters(thing.def.BaseMass);
            int duration = BulkHaulPlanner.ComputeTransferDurationTicks(liters, isPlumbingSourceOrDest: false);
            waitPump.defaultDuration = duration;
            ticksLeftThisToil = duration;
        };
        waitPump.WithProgressBarToilDelay(TargetIndex.A);

        Toil applyPump = ToilMaker.MakeToil("ApplyPumpIntoTank");
        applyPump.defaultCompleteMode = ToilCompleteMode.Instant;
        applyPump.initAction = () =>
        {
            Thing? thing = TargetA.Thing;
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (thing != null && !thing.Destroyed && thing.Spawned && !IsThingForbiddenForActor(thing) && tank != null)
            {
                tank.TryAddLiquid(thing);
            }

            job.SetTarget(TargetIndex.A, LocalTargetInfo.Invalid);
        };

        Toil jumpIfMore = ToilMaker.MakeToil("CheckMoreFillTargets");
        jumpIfMore.defaultCompleteMode = ToilCompleteMode.Instant;
        jumpIfMore.initAction = () =>
        {
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (tank == null || job.targetQueueA == null || job.targetQueueA.Count == 0)
            {
                return;
            }

            while (job.targetQueueA.Count > 0)
            {
                Thing? next = job.targetQueueA[0].Thing;
                if (next != null && !next.Destroyed && next.Spawned && tank.EstimateCanAddCount(next.def, next.stackCount) > 0)
                {
                    JumpToToil(extractNext);
                    return;
                }

                job.targetQueueA.RemoveAt(0);
            }
        };

        yield return extractNext;
        yield return gotoTarget;
        yield return waitPump;
        yield return applyPump;
        yield return jumpIfMore;
    }

    private bool IsThingForbiddenForActor(Thing thing)
    {
        return thing.IsForbidden(pawn) || (pawn.IsPrisonerOfColony && thing.IsForbidden(Faction.OfPlayer));
    }
}
