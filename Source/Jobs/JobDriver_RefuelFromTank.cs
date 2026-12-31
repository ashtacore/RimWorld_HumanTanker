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

        Toil gotoTarget = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch)
            .FailOn(IsRefuelTargetInvalid);

        Toil waitRefuel = ToilMaker.MakeToil("WaitRefuelFromTank");
        waitRefuel.defaultCompleteMode = ToilCompleteMode.Delay;
        waitRefuel.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        waitRefuel.FailOn(IsRefuelTargetInvalid);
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
            if (IsRefuelTargetInvalid())
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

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

        yield return gotoTarget;
        yield return waitRefuel;
        yield return applyRefuel;
    }

    private bool IsRefuelTargetInvalid()
    {
        Thing? target = TargetA.Thing;
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        CompRefuelable? comp = target?.TryGetComp<CompRefuelable>();
        if (target == null || !target.Spawned || target.Destroyed || tank == null || comp == null)
        {
            return true;
        }

        int needed = comp.GetFuelCountToFullyRefuel();
        ThingDef? matchingFuel = comp.Props.fuelFilter != null
            ? tank.FindFirstMatchingFuelDef(comp.Props.fuelFilter)
            : null;
        int available = matchingFuel != null ? tank.CountStored(matchingFuel) : 0;
        bool forbidden = target.IsForbidden(pawn) || (pawn.IsPrisonerOfColony && target.IsForbidden(Faction.OfPlayer));
        Faction expectedFaction = pawn.IsPrisonerOfColony ? Faction.OfPlayer : pawn.Faction;
        bool hostile = pawn.IsPrisonerOfColony ? target.HostileTo(Faction.OfPlayer) : target.HostileTo(pawn);
        bool autoRefuelAllowed = job.playerForced || (comp.allowAutoRefuel && comp.ShouldAutoRefuelNowIgnoringFuelPct);
        bool allowedWhenNotEmpty = comp.Props.allowRefuelIfNotEmpty || comp.FuelPercentOfMax <= 0f;

        return !TankJobGuardRules.IsRefuelTargetValidMidJob(
            existsAndSpawned: target.Spawned,
            isDestroyed: target.Destroyed,
            isForbiddenForActor: forbidden,
            isBurning: target.IsBurning(),
            isHostileToActor: hostile,
            matchesExpectedFaction: target.Faction == expectedFaction,
            isFull: comp.IsFull,
            autoRefuelAllowed: autoRefuelAllowed,
            allowedWhenNotEmpty: allowedWhenNotEmpty,
            hasMatchingFuel: matchingFuel != null,
            isAtomicFueling: comp.Props.atomicFueling,
            availableTankFuel: available,
            fuelNeeded: needed);
    }
}
