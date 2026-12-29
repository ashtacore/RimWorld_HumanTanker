using System;
using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Mod;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Jobs;

public sealed class JobDriver_RefuelFromTank : JobDriver
{
    private const int VanillaRefuelTicks = 240;

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        this.FailOn(() => TankUtility.TryGetTank(pawn) == null);
        this.FailOn(() =>
        {
            CompRefuelable? comp = TargetA.Thing?.TryGetComp<CompRefuelable>();
            return comp == null || comp.IsFull;
        });

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil waitRefuel = ToilMaker.MakeToil("WaitRefuelFromTank");
        waitRefuel.defaultCompleteMode = ToilCompleteMode.Delay;
        int duration = BulkHaulPlanner.ComputeRefuelDurationTicks(
            VanillaRefuelTicks,
            HumanTankerMod.Settings.RefuelSpeedMultiplier);
        waitRefuel.defaultDuration = duration;
        waitRefuel.initAction = () =>
        {
            ticksLeftThisToil = duration;
        };
        waitRefuel.WithProgressBarToilDelay(TargetIndex.A);

        Toil applyRefuel = ToilMaker.MakeToil("ApplyRefuelFromTank");
        applyRefuel.defaultCompleteMode = ToilCompleteMode.Instant;
        applyRefuel.initAction = () =>
        {
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            CompRefuelable? comp = TargetA.Thing?.TryGetComp<CompRefuelable>();
            if (tank == null || comp == null || comp.IsFull)
            {
                return;
            }

            int needed = comp.GetFuelCountToFullyRefuel();
            if (needed <= 0)
            {
                return;
            }

            ThingDef? matchingFuel = tank.FindFirstMatchingFuelDef(comp.Props.fuelFilter);
            if (matchingFuel == null)
            {
                return;
            }

            int available = tank.CountStored(matchingFuel);
            if (comp.Props.atomicFueling && available < needed)
            {
                return;
            }

            int remainingToRefuel = Math.Min(needed, available);
            int totalRefueled = 0;
            while (remainingToRefuel > 0)
            {
                if (!tank.TryExtractLiquid(matchingFuel, remainingToRefuel, out Thing? extracted) || extracted == null)
                {
                    break;
                }

                int amount = extracted.stackCount;
                extracted.Destroy();
                totalRefueled += amount;
                remainingToRefuel -= amount;
            }

            if (totalRefueled > 0)
            {
                comp.Refuel(totalRefueled);
            }
        };

        yield return waitRefuel;
        yield return applyRefuel;
    }
}
