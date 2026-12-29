using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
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

        yield return Toils_Goto.GotoCell(TargetIndex.A, PathEndMode.ClosestTouch);

        Toil dispense = ToilMaker.MakeToil("DispenseFromTank");
        dispense.defaultCompleteMode = ToilCompleteMode.Delay;
        dispense.initAction = () =>
        {
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            ThingDef? targetDef = tank?.GetFirstDispenseCandidateDef(pawn.Map, TargetA.Cell);
            if (tank == null || targetDef == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int stored = tank.CountStored(targetDef);
            float liters = stored * TankMath.ComputeUnitLiters(targetDef.BaseMass);
            ticksLeftThisToil = BulkHaulPlanner.ComputeTransferDurationTicks(liters, isPlumbingSourceOrDest: false);
        };
        dispense.WithProgressBarToilDelay(TargetIndex.A);
        dispense.AddFinishAction(() =>
        {
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            Map? map = pawn.Map;
            if (tank == null || map == null)
            {
                return;
            }

            ThingDef? targetDef = tank.GetFirstDispenseCandidateDef(map, TargetA.Cell);
            if (targetDef == null)
            {
                return;
            }

            int maxToDrop = job.count > 0 ? job.count : tank.CountStored(targetDef);
            int remaining = maxToDrop;
            while (remaining > 0)
            {
                int batch = System.Math.Min(remaining, targetDef.stackLimit);
                if (!tank.TryExtractLiquid(targetDef, batch, out Thing? extracted) || extracted == null)
                {
                    break;
                }

                if (!GenPlace.TryPlaceThing(extracted, TargetA.Cell, map, ThingPlaceMode.Near))
                {
                    tank.TryAddLiquid(extracted);
                    break;
                }

                remaining -= extracted.stackCount;
            }
        });

        yield return dispense;
    }
}
