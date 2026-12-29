using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Integrations;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Jobs;

public sealed class WorkGiver_PipeTransfer : WorkGiver_Scanner
{
    private readonly record struct PipeJobPlan(PipeTransferDecision Decision, ThingDef? LiquidDef);

    public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForGroup(ThingRequestGroup.BuildingArtificial);

    public override PathEndMode PathEndMode => PathEndMode.Touch;

    public override bool ShouldSkip(Pawn pawn, bool forced = false)
    {
        return !PipeSystemBridge.IsAvailable || !TankUtility.HasTank(pawn);
    }

    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        return TryPlanPipeJob(pawn, t, forced).Decision.Direction != PipeTransferDirection.None;
    }

    public override Job? JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        PipeJobPlan plan = TryPlanPipeJob(pawn, t, forced);
        if (plan.Decision.Direction == PipeTransferDirection.None || plan.Decision.UnitsToTransfer <= 0 || plan.LiquidDef == null)
        {
            return null;
        }

        JobDef jobDef = plan.Decision.Direction == PipeTransferDirection.PumpIntoNet
            ? HumanTankerJobDefOf.HumanTanker_PumpToPipeNet
            : HumanTankerJobDefOf.HumanTanker_FillFromPipeNet;

        Job job = JobMaker.MakeJob(jobDef, t);
        job.thingDefToCarry = plan.LiquidDef;
        job.count = plan.Decision.UnitsToTransfer;
        return job;
    }

    private static PipeJobPlan TryPlanPipeJob(Pawn pawn, Thing t, bool forced)
    {
        if (t == null || t.Destroyed || !t.Spawned || t.IsForbidden(pawn) || t.Faction != pawn.Faction)
        {
            return default;
        }

        if (!PipeSystemBridge.IsValidPipeAccessBuilding(t))
        {
            return default;
        }

        if (!PipeTransferCooldownRegistry.IsBuildingOperational(t))
        {
            return default;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null)
        {
            return default;
        }

        List<PipeNetHandle> handles = new(2);
        if (!PipeSystemBridge.TryGetPipeNets(t, handles))
        {
            return default;
        }

        PathEndMode endMode = t.def.hasInteractionCell ? PathEndMode.InteractionCell : PathEndMode.Touch;
        if (!pawn.CanReserveAndReach(t, endMode, Danger.Some, ignoreOtherReservations: forced))
        {
            return default;
        }

        bool excludedPumpBack = PipeNetTransferRules.IsExcludedPumpBackBuilding(t.def.defName);
        StoragePriority netPriority = (StoragePriority)PipeNetTransferRules.DefaultPipeNetImplicitPriority;

        for (int i = 0; i < handles.Count; i++)
        {
            PipeNetHandle handle = handles[i];
            if (!handle.IsValid)
            {
                continue;
            }

            bool coolingDown = !forced && PipeTransferCooldownRegistry.IsCoolingDown(pawn, handle.NetKey);
            int extractableForNet = tank.CountExtractableForPriority(handle.LiquidDef, netPriority);
            int tankCanAdd = tank.EstimateCanAddCount(handle.LiquidDef, int.MaxValue);
            StoragePriority fillPriority = tank.GetEffectivePriorityForDef(handle.LiquidDef);

            PipeTransferDecision decision = PipeNetTransferRules.PlanTransfer(
                isCoolingDown: coolingDown,
                isExcludedPumpBackTarget: excludedPumpBack,
                isRefrigeratedNet: handle.IsRefrigeratedNet,
                tankHasRefrigeration: tank.HasRefrigeration,
                tankAllowPullOverride: tank.AllowPullFromRefrigeratedNetOverride,
                hasHigherPriorityImmediateDestination: false,
                tankExtractableUnitsForNet: extractableForNet,
                tankCanAddUnitsOfNetFluid: tankCanAdd,
                netLiveStored: handle.GetCurrentStored(),
                netAvailableCapacity: handle.GetAvailableCapacity(),
                tankFillPriority: (int)fillPriority);

            if (decision.Direction != PipeTransferDirection.None && decision.UnitsToTransfer > 0)
            {
                return new PipeJobPlan(decision, handle.LiquidDef);
            }
        }

        return default;
    }
}
