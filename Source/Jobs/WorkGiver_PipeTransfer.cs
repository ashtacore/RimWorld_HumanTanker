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
    public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForGroup(ThingRequestGroup.BuildingArtificial);

    public override PathEndMode PathEndMode => PathEndMode.Touch;

    public override bool ShouldSkip(Pawn pawn, bool forced = false)
    {
        return !PipeSystemBridge.IsAvailable || !TankUtility.HasTank(pawn);
    }

    public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        return TryPlanPipeJob(pawn, t, forced).Direction != PipeTransferDirection.None;
    }

    public override Job? JobOnThing(Pawn pawn, Thing t, bool forced = false)
    {
        PipeTransferDecision decision = TryPlanPipeJob(pawn, t, forced);
        if (decision.Direction == PipeTransferDirection.None || decision.UnitsToTransfer <= 0)
        {
            return null;
        }

        JobDef jobDef = decision.Direction == PipeTransferDirection.PumpIntoNet
            ? HumanTankerJobDefOf.HumanTanker_PumpToPipeNet
            : HumanTankerJobDefOf.HumanTanker_FillFromPipeNet;

        Job job = JobMaker.MakeJob(jobDef, t);
        job.count = decision.UnitsToTransfer;
        return job;
    }

    private static PipeTransferDecision TryPlanPipeJob(Pawn pawn, Thing t, bool forced)
    {
        if (t == null || t.Destroyed || !t.Spawned || t.IsForbidden(pawn) || t.Faction != pawn.Faction)
        {
            return default;
        }

        if (!PipeNetTransferRules.IsValidPipeAccessBuilding(t.def.defName))
        {
            return default;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null)
        {
            return default;
        }

        CompPowerTrader? power = t.TryGetComp<CompPowerTrader>();
        if (power != null && !power.PowerOn)
        {
            return default;
        }

        CompFlickable? flick = t.TryGetComp<CompFlickable>();
        if (flick != null && !flick.SwitchIsOn)
        {
            return default;
        }

        if (!PipeSystemBridge.TryGetPipeNet(t, out PipeNetHandle handle) || !handle.IsValid)
        {
            return default;
        }

        PathEndMode endMode = t.def.hasInteractionCell ? PathEndMode.InteractionCell : PathEndMode.Touch;
        if (!pawn.CanReserveAndReach(t, endMode, Danger.Some, ignoreOtherReservations: forced))
        {
            return default;
        }

        bool coolingDown = !forced && PipeTransferCooldownRegistry.IsCoolingDown(pawn, handle.NetKey);
        bool excludedPumpBack = PipeNetTransferRules.IsExcludedPumpBackBuilding(t.def.defName);
        StoragePriority netPriority = (StoragePriority)PipeNetTransferRules.DefaultPipeNetImplicitPriority;

        // Only count units stored in chambers whose priority is strictly below the PipeNet's implicit priority
        int extractableForNet = tank.CountExtractableForPriority(handle.LiquidDef, netPriority);
        int tankCanAdd = tank.EstimateCanAddCount(handle.LiquidDef, int.MaxValue);
        StoragePriority fillPriority = tank.GetEffectivePriorityForDef(handle.LiquidDef);
        int effectivePriorityForDecision = extractableForNet > 0
            ? (int)StoragePriority.Unstored
            : (int)fillPriority;

        return PipeNetTransferRules.PlanTransfer(
            isCoolingDown: coolingDown,
            isExcludedPumpBackTarget: excludedPumpBack,
            isRefrigeratedNet: handle.IsRefrigeratedNet,
            tankHasRefrigeration: tank.HasRefrigeration,
            tankAllowPullOverride: tank.AllowPullFromRefrigeratedNetOverride,
            hasHigherPriorityImmediateDestination: false,
            tankStoredUnitsOfNetFluid: extractableForNet,
            tankCanAddUnitsOfNetFluid: tankCanAdd,
            netLiveStored: handle.GetCurrentStored(),
            netAvailableCapacity: handle.GetAvailableCapacity(),
            tankPriority: effectivePriorityForDecision);
    }
}
