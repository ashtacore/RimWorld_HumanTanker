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

    // Reusable per-scan scratch list to avoid allocating a List<PipeNetHandle> on every HasJobOnThing probe
    private static readonly List<PipeNetHandle> PipeScratch = new(2);

    public override PathEndMode PathEndMode => PathEndMode.Touch;

    public override bool ShouldSkip(Pawn pawn, bool forced = false)
    {
        if (pawn.IsPrisonerOfColony && !PrisonExpandedBridge.AllowsTankWork(pawn))
        {
            return true;
        }

        return !PipeSystemBridge.IsAvailable
            || !TankUtility.HasTank(pawn)
            || !PipeSystemBridge.HasAnyPipeAccessBuildingOnMap(pawn.Map);
    }

    public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn)
    {
        Map? map = pawn?.Map;
        if (map == null || !PipeSystemBridge.IsAvailable)
        {
            yield break;
        }

        IReadOnlyList<ThingDef> defs = PipeSystemBridge.GetPipeAccessBuildingDefs();
        for (int i = 0; i < defs.Count; i++)
        {
            List<Thing> things = map.listerThings.ThingsOfDef(defs[i]);
            for (int j = 0; j < things.Count; j++)
            {
                yield return things[j];
            }
        }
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
        if (!PipeTransferCooldownRegistry.IsBuildingValidForActor(pawn, t))
        {
            return default;
        }

        if (!PipeSystemBridge.IsValidPipeAccessBuilding(t))
        {
            return default;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null)
        {
            return default;
        }

        List<PipeNetHandle> handles = PipeScratch;
        try
        {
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
                int extractableForNet = tank.CountExtractableForPriority(handle.LiquidDef, netPriority, allowRotten: false);
                int totalStoredForNet = forced ? tank.CountStored(handle.LiquidDef, allowRotten: false) : extractableForNet;
                int tankCanAdd = tank.EstimateCanAddCount(handle.LiquidDef, int.MaxValue);
                StoragePriority fillPriority = tank.GetEffectivePriorityForDef(handle.LiquidDef);
                float liveStored = handle.GetCurrentStored();
                float availableCap = handle.GetAvailableCapacity();

                // Check for genuine external higher-priority storage destination space only when a passive pull
                // is not independently authorized (strictly > both netPriority and fillPriority so
                // WorkGiver_DispenseTank immediately empties the tank into that destination, and capped to
                // actual free space so excess fluid never rots inside an unrefrigerated tank).
                int immediateDestFreeUnits = 0;
                bool needsOnDemandAuth = !forced
                    && !coolingDown
                    && tankCanAdd >= PipeNetTransferRules.DefaultMinTransferUnits
                    && liveStored >= PipeNetTransferRules.DefaultMinTransferUnits
                    && ((handle.IsRefrigeratedNet && !tank.EffectiveAllowPullFromRefrigeratedNet)
                        || (int)fillPriority <= (int)netPriority);
                if (needsOnDemandAuth)
                {
                    StoragePriority threshold = (StoragePriority)System.Math.Max((int)netPriority, (int)fillPriority);
                    immediateDestFreeUnits = CountHigherPriorityImmediateDestinationSpace(
                        pawn,
                        handle.LiquidDef,
                        threshold,
                        handle.NetKey,
                        tankCanAdd);
                }

                PipeTransferDecision decision = PipeNetTransferRules.PlanTransfer(
                    isCoolingDown: coolingDown,
                    isExcludedPumpBackTarget: excludedPumpBack,
                    isRefrigeratedNet: handle.IsRefrigeratedNet,
                    tankHasRefrigeration: tank.HasRefrigeration,
                    tankAllowPullOverride: tank.AllowPullFromRefrigeratedNetOverride,
                    hasHigherPriorityImmediateDestination: immediateDestFreeUnits > 0,
                    tankExtractableUnitsForNet: extractableForNet,
                    tankCanAddUnitsOfNetFluid: tankCanAdd,
                    netLiveStored: liveStored,
                    netAvailableCapacity: availableCap,
                    tankFillPriority: (int)fillPriority,
                    isForced: forced,
                    tankTotalStoredUnitsOfNetFluid: totalStoredForNet,
                    immediateDestinationFreeUnits: immediateDestFreeUnits);

                if (decision.Direction != PipeTransferDirection.None && decision.UnitsToTransfer > 0)
                {
                    return new PipeJobPlan(decision, handle.LiquidDef);
                }
            }

            return default;
        }
        finally
        {
            handles.Clear();
        }
    }

    private static int CountHigherPriorityImmediateDestinationSpace(
        Pawn pawn,
        ThingDef liquidDef,
        StoragePriority minExclusivePriority,
        int sourceNetKey,
        int maxNeeded)
    {
        Map? map = pawn.Map;
        if (map?.haulDestinationManager == null || maxNeeded <= 0)
        {
            return 0;
        }

        bool isRottable = liquidDef.HasComp(typeof(CompRottable));
        Faction expectedFaction = pawn.IsPrisonerOfColony ? Faction.OfPlayer : pawn.Faction;
        PrisonExpandedSectorContext sectorCtx = PrisonExpandedBridge.GetSectorContext(pawn);
        int totalSpace = 0;

        List<SlotGroup> groups = map.haulDestinationManager.AllGroupsListInPriorityOrder;
        for (int i = 0; i < groups.Count; i++)
        {
            SlotGroup group = groups[i];
            if (group.Settings.Priority <= minExclusivePriority)
            {
                break; // List is sorted descending by priority
            }

            if (group.parent == null || !group.parent.HaulDestinationEnabled || group.parent is Pawn)
            {
                continue;
            }

            if (group.parent is Thing parentThing)
            {
                if (parentThing.Faction != expectedFaction)
                {
                    continue;
                }

                if (PipeSystemBridge.IsPipeStorageEndpointForNet(parentThing, sourceNetKey))
                {
                    continue;
                }
            }

            if (!group.Settings.AllowedToAccept(liquidDef))
            {
                continue;
            }

            if (isRottable && !group.Settings.filter.Allows(SpecialThingFilterDefOf.AllowFresh))
            {
                continue;
            }

            List<IntVec3> cells = group.CellsList;
            for (int c = 0; c < cells.Count; c++)
            {
                IntVec3 cell = cells[c];
                if (!cell.IsValid
                    || !PrisonExpandedBridge.IsCellAllowed(in sectorCtx, cell)
                    || cell.IsForbidden(pawn)
                    || cell.ContainsStaticFire(map)
                    || HasStorageBlockerAt(cell, map))
                {
                    continue;
                }

                int space = cell.GetItemStackSpaceLeftFor(map, liquidDef);
                if (space <= 0)
                {
                    continue;
                }

                if (!pawn.CanReserveAndReach(cell, PathEndMode.ClosestTouch, Danger.Some))
                {
                    continue;
                }

                totalSpace += space;
                if (totalSpace >= maxNeeded)
                {
                    return maxNeeded;
                }
            }
        }

        return totalSpace;
    }

    private static bool HasStorageBlockerAt(IntVec3 cell, Map map)
    {
        List<Thing> things = map.thingGrid.ThingsListAt(cell);
        for (int i = 0; i < things.Count; i++)
        {
            Thing existing = things[i];
            if (existing.def.EverStorable(false))
            {
                continue;
            }

            if (existing.def.entityDefToBuild != null
                && existing.def.entityDefToBuild.passability != Traversability.Standable)
            {
                return true;
            }

            if (existing.def.surfaceType == SurfaceType.None
                && existing.def.passability != Traversability.Standable)
            {
                return true;
            }
        }

        return false;
    }
}
