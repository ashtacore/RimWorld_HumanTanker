using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Integrations;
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
        this.FailOn(() => pawn.IsPrisonerOfColony && pawn.IsHashIntervalTick(30) && !PrisonExpandedBridge.AllowsTankWork(pawn));

        Toil extractNext = ToilMaker.MakeToil("ExtractNextTankFillTarget");
        extractNext.initAction = () =>
        {
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (TargetA.HasThing && IsValidFillThing(TargetA.Thing, tank))
            {
                return;
            }

            if (job.targetQueueA != null)
            {
                while (job.targetQueueA.Count > 0)
                {
                    LocalTargetInfo nextTarget = job.targetQueueA[0];
                    job.targetQueueA.RemoveAt(0);
                    if (nextTarget.HasThing && IsValidFillThing(nextTarget.Thing, tank))
                    {
                        job.SetTarget(TargetIndex.A, nextTarget);
                        return;
                    }
                }
            }

            EndJobWith(JobCondition.Succeeded);
        };

        Toil gotoTarget = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch)
            .FailOnDespawnedNullOrForbidden(TargetIndex.A)
            .FailOn(() => !IsCurrentFillTargetValid());

        Toil waitPump = ToilMaker.MakeToil("WaitPumpIntoTank");
        waitPump.defaultCompleteMode = ToilCompleteMode.Delay;
        waitPump.defaultDuration = BulkHaulPlanner.MinTransferTicks;
        waitPump.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        waitPump.FailOnCannotTouch(TargetIndex.A, PathEndMode.ClosestTouch);
        waitPump.FailOn(() => !IsCurrentFillTargetValid());
        waitPump.initAction = () =>
        {
            Thing? thing = TargetA.Thing;
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (!IsValidFillThing(thing, tank) || thing == null || tank == null)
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
            if (IsValidFillThing(thing, tank) && thing != null && tank != null)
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
                if (IsValidFillThing(next, tank))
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

    private bool IsCurrentFillTargetValid()
    {
        return TargetA.HasThing && IsValidFillThing(TargetA.Thing, TankUtility.TryGetTank(pawn));
    }

    private bool IsValidFillThing(Thing? thing, Hediff_HumanTank? tank)
    {
        if (thing == null || tank == null)
        {
            return false;
        }

        bool forbidden = IsThingForbiddenForActor(thing)
            || (pawn.IsPrisonerOfColony && !PrisonExpandedBridge.IsCellAllowedForPrisoner(pawn, thing.Position));

        return TankJobGuardRules.IsFillTargetValidMidJob(
            existsAndSpawned: thing.Spawned,
            isDestroyed: thing.Destroyed,
            isForbiddenForActor: forbidden,
            isBurning: thing.IsBurning(),
            tankCanAddUnits: tank.EstimateCanAddCount(thing.def, 1));
    }

    private bool IsThingForbiddenForActor(Thing thing)
    {
        return thing.IsForbidden(pawn) || (pawn.IsPrisonerOfColony && thing.IsForbidden(Faction.OfPlayer));
    }
}
