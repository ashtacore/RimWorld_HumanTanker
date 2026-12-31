using System;
using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Integrations;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Jobs;

public static class PipeTransferCooldownRegistry
{
    private static readonly PipeNetCooldownTracker Tracker = new();
    private static Game? _lastGame;

    public static bool IsCoolingDown(Pawn pawn, int netKey)
    {
        EnsureGame();
        return Tracker.IsCoolingDown(pawn.thingIDNumber, netKey, Find.TickManager?.TicksGame ?? 0);
    }

    public static void RecordTransfer(Pawn pawn, int netKey)
    {
        EnsureGame();
        Tracker.RecordTransfer(pawn.thingIDNumber, netKey, Find.TickManager?.TicksGame ?? 0);
    }

    private static void EnsureGame()
    {
        if (!ReferenceEquals(_lastGame, Current.Game))
        {
            _lastGame = Current.Game;
            Tracker.Clear();
        }
    }

    internal static bool IsBuildingOperational(Thing? target)
    {
        if (target == null || target.Destroyed || !target.Spawned)
        {
            return false;
        }

        CompPowerTrader? power = target.TryGetComp<CompPowerTrader>();
        if (power != null && !power.PowerOn)
        {
            return false;
        }

        CompFlickable? flick = target.TryGetComp<CompFlickable>();
        if (flick != null && !flick.SwitchIsOn)
        {
            return false;
        }

        return true;
    }

    internal static bool IsBuildingValidForActor(Pawn pawn, Thing? target)
    {
        if (pawn == null || target == null)
        {
            return false;
        }

        bool forbidden = target.IsForbidden(pawn)
            || (pawn.IsPrisonerOfColony
                && (target.IsForbidden(Faction.OfPlayer)
                    || !PrisonExpandedBridge.IsCellAllowedForPrisoner(pawn, target.Position)));
        Faction expectedFaction = pawn.IsPrisonerOfColony ? Faction.OfPlayer : pawn.Faction;
        return TankJobGuardRules.IsPipeBuildingValidForActor(
            existsAndSpawned: target.Spawned,
            isDestroyed: target.Destroyed,
            isForbiddenForActor: forbidden,
            isBurning: target.IsBurning(),
            isOperational: IsBuildingOperational(target),
            matchesExpectedFaction: target.Faction == expectedFaction);
    }
}

public sealed class JobDriver_FillFromPipeNet : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        this.FailOn(() => TankUtility.TryGetTank(pawn) == null || !PipeTransferCooldownRegistry.IsBuildingValidForActor(pawn, TargetA.Thing));
        this.FailOn(() => pawn.IsPrisonerOfColony && pawn.IsHashIntervalTick(30) && !PrisonExpandedBridge.AllowsTankWork(pawn));

        PathEndMode endMode = TargetA.Thing?.def.hasInteractionCell == true ? PathEndMode.InteractionCell : PathEndMode.Touch;
        Toil gotoTarget = Toils_Goto.GotoThing(TargetIndex.A, endMode)
            .FailOn(IsPipeFillUnavailable);
        yield return gotoTarget;

        Toil waitFill = ToilMaker.MakeToil("WaitFillFromPipeNet");
        waitFill.defaultCompleteMode = ToilCompleteMode.Delay;
        waitFill.defaultDuration = BulkHaulPlanner.MinTransferTicks;
        waitFill.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        waitFill.FailOnCannotTouch(TargetIndex.A, endMode);
        waitFill.FailOn(IsPipeFillUnavailable);
        waitFill.initAction = () =>
        {
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (tank == null || !PipeSystemBridge.TryGetPipeNetForLiquid(TargetA.Thing, job.thingDefToCarry, out PipeNetHandle handle) || !handle.IsValid)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int canAdd = tank.EstimateCanAddCount(handle.LiquidDef, job.count > 0 ? job.count : int.MaxValue);
            int available = (int)MathF.Floor(handle.GetCurrentStored());
            int transfer = Math.Min(canAdd, available);
            if (transfer <= 0)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            float liters = transfer * TankMath.ComputeUnitLiters(handle.LiquidDef.BaseMass);
            int duration = BulkHaulPlanner.ComputeTransferDurationTicks(liters, isPlumbingSourceOrDest: true);
            waitFill.defaultDuration = duration;
            ticksLeftThisToil = duration;
        };
        waitFill.WithProgressBarToilDelay(TargetIndex.A);

        Toil applyFill = ToilMaker.MakeToil("ApplyFillFromPipeNet");
        applyFill.defaultCompleteMode = ToilCompleteMode.Instant;
        applyFill.initAction = () =>
        {
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (tank == null
                || !PipeTransferCooldownRegistry.IsBuildingValidForActor(pawn, TargetA.Thing)
                || !PipeSystemBridge.TryGetPipeNetForLiquid(TargetA.Thing, job.thingDefToCarry, out PipeNetHandle handle)
                || !handle.IsValid)
            {
                return;
            }

            int canAdd = tank.EstimateCanAddCount(handle.LiquidDef, job.count > 0 ? job.count : int.MaxValue);
            int available = (int)MathF.Floor(handle.GetCurrentStored());
            int requested = Math.Min(canAdd, available);
            if (requested <= 0)
            {
                PipeTransferCooldownRegistry.RecordTransfer(pawn, handle.NetKey);
                return;
            }

            float drawn = handle.TryDrawFromNet(requested);
            int drawnUnits = (int)MathF.Floor(drawn + 0.0001f);
            float fractionalRemainder = drawn - drawnUnits;
            if (fractionalRemainder > 0.0001f)
            {
                handle.TryAddToNet(fractionalRemainder);
            }

            int unabsorbedTotal = 0;
            int remaining = drawnUnits;
            while (remaining > 0)
            {
                int stackSize = Math.Min(remaining, handle.LiquidDef.stackLimit);
                Thing item = ThingMaker.MakeThing(handle.LiquidDef);
                item.stackCount = stackSize;
                handle.CopyNetIngredientsTo(item);
                int added = tank.TryAddLiquid(item);
                if (added < stackSize)
                {
                    if (!item.Destroyed && item.holdingOwner == null)
                    {
                        unabsorbedTotal += item.stackCount;
                        item.Destroy();
                    }

                    // Also account for any remaining units drawn from the net that were not yet spawned
                    unabsorbedTotal += remaining - stackSize;
                    break;
                }

                remaining -= stackSize;
            }

            if (unabsorbedTotal > 0)
            {
                float returned = handle.TryAddToNet(unabsorbedTotal);
                int returnedUnits = Math.Min(unabsorbedTotal, (int)MathF.Floor(returned + 0.0001f));
                float fractionalReturnedExcess = returned - returnedUnits;
                if (fractionalReturnedExcess > 0.0001f)
                {
                    handle.TryDrawFromNet(fractionalReturnedExcess);
                }

                int stillLeft = Math.Max(0, unabsorbedTotal - returnedUnits);
                while (stillLeft > 0 && pawn.Map != null)
                {
                    int dropBatch = Math.Min(stillLeft, handle.LiquidDef.stackLimit);
                    Thing drop = ThingMaker.MakeThing(handle.LiquidDef);
                    drop.stackCount = dropBatch;
                    handle.CopyNetIngredientsTo(drop);
                    GenPlace.TryPlaceThing(drop, pawn.Position, pawn.Map, ThingPlaceMode.Near);
                    stillLeft -= dropBatch;
                }
            }

            PipeTransferCooldownRegistry.RecordTransfer(pawn, handle.NetKey);
        };

        yield return waitFill;
        yield return applyFill;
    }

    private bool IsPipeFillUnavailable()
    {
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null
            || !PipeSystemBridge.TryGetPipeNetForLiquid(TargetA.Thing, job.thingDefToCarry, out PipeNetHandle handle)
            || !handle.IsValid)
        {
            return true;
        }

        return tank.EstimateCanAddCount(handle.LiquidDef, 1) <= 0 || handle.GetCurrentStored() < 1f;
    }
}

public sealed class JobDriver_PumpToPipeNet : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        this.FailOn(() => TankUtility.TryGetTank(pawn) == null || !PipeTransferCooldownRegistry.IsBuildingValidForActor(pawn, TargetA.Thing));
        this.FailOn(() => pawn.IsPrisonerOfColony && pawn.IsHashIntervalTick(30) && !PrisonExpandedBridge.AllowsTankWork(pawn));

        PathEndMode endMode = TargetA.Thing?.def.hasInteractionCell == true ? PathEndMode.InteractionCell : PathEndMode.Touch;
        Toil gotoTarget = Toils_Goto.GotoThing(TargetIndex.A, endMode)
            .FailOn(IsPipePumpUnavailable);
        yield return gotoTarget;

        Toil waitPump = ToilMaker.MakeToil("WaitPumpToPipeNet");
        waitPump.defaultCompleteMode = ToilCompleteMode.Delay;
        waitPump.defaultDuration = BulkHaulPlanner.MinTransferTicks;
        waitPump.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        waitPump.FailOnCannotTouch(TargetIndex.A, endMode);
        waitPump.FailOn(IsPipePumpUnavailable);
        waitPump.initAction = () =>
        {
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (tank == null
                || TargetA.Thing == null
                || PipeNetTransferRules.IsExcludedPumpBackBuilding(TargetA.Thing.def.defName)
                || !PipeSystemBridge.TryGetPipeNetForLiquid(TargetA.Thing, job.thingDefToCarry, out PipeNetHandle handle)
                || !handle.IsValid)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            StoragePriority netPriority = (StoragePriority)PipeNetTransferRules.DefaultPipeNetImplicitPriority;
            int stored = job.playerForced
                ? tank.CountStored(handle.LiquidDef, allowRotten: false)
                : tank.CountExtractableForPriority(handle.LiquidDef, netPriority, allowRotten: false);
            int netFree = (int)MathF.Floor(handle.GetAvailableCapacity());
            int transfer = Math.Min(job.count > 0 ? Math.Min(job.count, stored) : stored, netFree);
            if (transfer <= 0)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            float liters = transfer * TankMath.ComputeUnitLiters(handle.LiquidDef.BaseMass);
            int duration = BulkHaulPlanner.ComputeTransferDurationTicks(liters, isPlumbingSourceOrDest: true);
            waitPump.defaultDuration = duration;
            ticksLeftThisToil = duration;
        };
        waitPump.WithProgressBarToilDelay(TargetIndex.A);

        Toil applyPump = ToilMaker.MakeToil("ApplyPumpToPipeNet");
        applyPump.defaultCompleteMode = ToilCompleteMode.Instant;
        applyPump.initAction = () =>
        {
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (tank == null
                || TargetA.Thing == null
                || !PipeTransferCooldownRegistry.IsBuildingValidForActor(pawn, TargetA.Thing)
                || PipeNetTransferRules.IsExcludedPumpBackBuilding(TargetA.Thing.def.defName)
                || !PipeSystemBridge.TryGetPipeNetForLiquid(TargetA.Thing, job.thingDefToCarry, out PipeNetHandle handle)
                || !handle.IsValid)
            {
                return;
            }

            StoragePriority netPriority = (StoragePriority)PipeNetTransferRules.DefaultPipeNetImplicitPriority;
            int stored = job.playerForced
                ? tank.CountStored(handle.LiquidDef, allowRotten: false)
                : tank.CountExtractableForPriority(handle.LiquidDef, netPriority, allowRotten: false);
            int netFree = (int)MathF.Floor(handle.GetAvailableCapacity());
            int toPump = Math.Min(job.count > 0 ? Math.Min(job.count, stored) : stored, netFree);
            if (toPump <= 0)
            {
                PipeTransferCooldownRegistry.RecordTransfer(pawn, handle.NetKey);
                return;
            }

            // Extract first so PipeNet never receives liquid without matching tank removal
            List<Thing> extractedStacks = new();
            int totalExtracted = 0;
            int remaining = toPump;
            while (remaining > 0)
            {
                bool got = tank.TryExtractLiquidForDestinationPriority(handle.LiquidDef, remaining, netPriority, out Thing? extracted, allowRotten: false);
                if ((!got || extracted == null) && job.playerForced)
                {
                    got = tank.TryExtractLiquid(handle.LiquidDef, remaining, out extracted, allowRotten: false);
                }

                if (!got || extracted == null)
                {
                    break;
                }

                extractedStacks.Add(extracted);
                totalExtracted += extracted.stackCount;
                remaining -= extracted.stackCount;
            }

            if (totalExtracted <= 0)
            {
                PipeTransferCooldownRegistry.RecordTransfer(pawn, handle.NetKey);
                return;
            }

            float acceptedFloat = handle.TryAddToNet(totalExtracted);
            int acceptedUnits = Math.Min(totalExtracted, (int)MathF.Floor(acceptedFloat + 0.0001f));
            float fractionalExcess = acceptedFloat - acceptedUnits;
            if (fractionalExcess > 0.0001f)
            {
                handle.TryDrawFromNet(fractionalExcess);
            }

            int toConsume = acceptedUnits;
            for (int i = 0; i < extractedStacks.Count; i++)
            {
                Thing stack = extractedStacks[i];
                if (toConsume > 0)
                {
                    handle.CopyThingIngredientsToNet(stack);
                }

                if (toConsume >= stack.stackCount)
                {
                    toConsume -= stack.stackCount;
                    stack.Destroy();
                }
                else
                {
                    if (toConsume > 0)
                    {
                        stack.stackCount -= toConsume;
                        toConsume = 0;
                    }

                    tank.TryAddLiquid(stack);
                    if (!stack.Destroyed && !stack.Spawned && stack.stackCount > 0 && stack.holdingOwner == null && pawn.Map != null)
                    {
                        GenPlace.TryPlaceThing(stack, pawn.Position, pawn.Map, ThingPlaceMode.Near);
                    }
                }
            }

            PipeTransferCooldownRegistry.RecordTransfer(pawn, handle.NetKey);
        };

        yield return waitPump;
        yield return applyPump;
    }

    private bool IsPipePumpUnavailable()
    {
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null
            || TargetA.Thing == null
            || PipeNetTransferRules.IsExcludedPumpBackBuilding(TargetA.Thing.def.defName)
            || !PipeSystemBridge.TryGetPipeNetForLiquid(TargetA.Thing, job.thingDefToCarry, out PipeNetHandle handle)
            || !handle.IsValid)
        {
            return true;
        }

        StoragePriority netPriority = (StoragePriority)PipeNetTransferRules.DefaultPipeNetImplicitPriority;
        int stored = job.playerForced
            ? tank.CountStored(handle.LiquidDef, allowRotten: false)
            : tank.CountExtractableForPriority(handle.LiquidDef, netPriority, allowRotten: false);
        return stored <= 0 || handle.GetAvailableCapacity() < 1f;
    }
}
