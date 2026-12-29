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
        this.FailOn(() => TankUtility.TryGetTank(pawn) == null);

        PathEndMode endMode = TargetA.Thing?.def.hasInteractionCell == true ? PathEndMode.InteractionCell : PathEndMode.Touch;
        yield return Toils_Goto.GotoThing(TargetIndex.A, endMode);

        Toil waitFill = ToilMaker.MakeToil("WaitFillFromPipeNet");
        waitFill.defaultCompleteMode = ToilCompleteMode.Delay;
        waitFill.defaultDuration = BulkHaulPlanner.MinTransferTicks;
        waitFill.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        waitFill.FailOnCannotTouch(TargetIndex.A, endMode);
        waitFill.initAction = () =>
        {
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (tank == null || !PipeSystemBridge.TryGetPipeNet(TargetA.Thing, out PipeNetHandle handle) || !handle.IsValid)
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
            if (tank == null || !PipeSystemBridge.TryGetPipeNet(TargetA.Thing, out PipeNetHandle handle) || !handle.IsValid)
            {
                return;
            }

            int canAdd = tank.EstimateCanAddCount(handle.LiquidDef, job.count > 0 ? job.count : int.MaxValue);
            int available = (int)MathF.Floor(handle.GetCurrentStored());
            int requested = Math.Min(canAdd, available);
            if (requested <= 0)
            {
                return;
            }

            float drawn = handle.TryDrawFromNet(requested);
            int drawnUnits = (int)MathF.Floor(drawn + 0.001f);
            if (drawnUnits <= 0)
            {
                return;
            }

            int remaining = drawnUnits;
            while (remaining > 0)
            {
                int stackSize = Math.Min(remaining, handle.LiquidDef.stackLimit);
                Thing item = ThingMaker.MakeThing(handle.LiquidDef);
                item.stackCount = stackSize;
                int added = tank.TryAddLiquid(item);
                if (added < stackSize && !item.Destroyed && item.stackCount > 0 && item.holdingOwner == null)
                {
                    int leftover = item.stackCount;
                    float returned = handle.TryAddToNet(leftover);
                    int returnedUnits = (int)MathF.Floor(returned + 0.001f);
                    if (returnedUnits >= leftover)
                    {
                        item.Destroy();
                    }
                    else
                    {
                        item.stackCount -= returnedUnits;
                        if (pawn.Map != null)
                        {
                            GenPlace.TryPlaceThing(item, pawn.Position, pawn.Map, ThingPlaceMode.Near);
                        }
                        else
                        {
                            item.Destroy();
                        }
                    }

                    break;
                }

                remaining -= stackSize;
            }

            PipeTransferCooldownRegistry.RecordTransfer(pawn, handle.NetKey);
        };

        yield return waitFill;
        yield return applyFill;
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
        this.FailOn(() => TankUtility.TryGetTank(pawn) == null);

        PathEndMode endMode = TargetA.Thing?.def.hasInteractionCell == true ? PathEndMode.InteractionCell : PathEndMode.Touch;
        yield return Toils_Goto.GotoThing(TargetIndex.A, endMode);

        Toil waitPump = ToilMaker.MakeToil("WaitPumpToPipeNet");
        waitPump.defaultCompleteMode = ToilCompleteMode.Delay;
        waitPump.defaultDuration = BulkHaulPlanner.MinTransferTicks;
        waitPump.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        waitPump.FailOnCannotTouch(TargetIndex.A, endMode);
        waitPump.initAction = () =>
        {
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (tank == null
                || TargetA.Thing == null
                || PipeNetTransferRules.IsExcludedPumpBackBuilding(TargetA.Thing.def.defName)
                || !PipeSystemBridge.TryGetPipeNet(TargetA.Thing, out PipeNetHandle handle)
                || !handle.IsValid)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            StoragePriority netPriority = (StoragePriority)PipeNetTransferRules.DefaultPipeNetImplicitPriority;
            int stored = tank.CountExtractableForPriority(handle.LiquidDef, netPriority);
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
                || PipeNetTransferRules.IsExcludedPumpBackBuilding(TargetA.Thing.def.defName)
                || !PipeSystemBridge.TryGetPipeNet(TargetA.Thing, out PipeNetHandle handle)
                || !handle.IsValid)
            {
                return;
            }

            StoragePriority netPriority = (StoragePriority)PipeNetTransferRules.DefaultPipeNetImplicitPriority;
            int stored = tank.CountExtractableForPriority(handle.LiquidDef, netPriority);
            int netFree = (int)MathF.Floor(handle.GetAvailableCapacity());
            int toPump = Math.Min(job.count > 0 ? Math.Min(job.count, stored) : stored, netFree);
            if (toPump <= 0)
            {
                return;
            }

            float acceptedFloat = handle.TryAddToNet(toPump);
            int accepted = (int)MathF.Floor(acceptedFloat + 0.001f);
            int remainingToRemove = accepted;
            while (remainingToRemove > 0)
            {
                if (!tank.TryExtractLiquidForDestinationPriority(handle.LiquidDef, remainingToRemove, netPriority, out Thing? extracted) || extracted == null)
                {
                    break;
                }

                int taken = extracted.stackCount;
                extracted.Destroy();
                remainingToRemove -= taken;
            }

            if (accepted > 0)
            {
                PipeTransferCooldownRegistry.RecordTransfer(pawn, handle.NetKey);
            }
        };

        yield return waitPump;
        yield return applyPump;
    }
}
