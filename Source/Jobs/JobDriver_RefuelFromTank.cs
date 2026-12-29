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

        yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil refuel = ToilMaker.MakeToil("RefuelFromTank");
        refuel.defaultCompleteMode = ToilCompleteMode.Delay;
        refuel.initAction = () =>
        {
            ticksLeftThisToil = BulkHaulPlanner.ComputeRefuelDurationTicks(
                VanillaRefuelTicks,
                HumanTankerMod.Settings.RefuelSpeedMultiplier);
        };
        refuel.WithProgressBarToilDelay(TargetIndex.A);
        refuel.AddFinishAction(() =>
        {
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            CompRefuelable? comp = TargetA.Thing?.TryGetComp<CompRefuelable>();
            if (tank == null || comp == null)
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

            int toTake = Math.Min(needed, tank.CountStored(matchingFuel));
            if (toTake <= 0)
            {
                return;
            }

            if (tank.TryExtractLiquid(matchingFuel, toTake, out Thing? extracted) && extracted != null)
            {
                int amount = extracted.stackCount;
                extracted.Destroy();
                comp.Refuel(amount);
            }
        });

        yield return refuel;
    }
}
