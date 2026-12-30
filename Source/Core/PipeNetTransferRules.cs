using System;
using System.Collections.Generic;

namespace HumanTanker.Core;

public enum PipeTransferDirection
{
    None,
    FillFromNet,
    PumpIntoNet
}

public readonly record struct PipeTransferDecision(PipeTransferDirection Direction, int UnitsToTransfer);

public static class PipeNetTransferRules
{
    public const int DefaultCooldownTicks = 900;
    public const int DefaultMinTransferUnits = 2;
    public const int DefaultPipeNetImplicitPriority = 2; // Equivalent to StoragePriority.Normal

    private static readonly string[] KnownAccessBuildingDefNames =
    [
        "VNPE_NutrientPasteDripper",
        "VNPE_NutrientPasteTap",
        "VNPE_NutrientPasteVat",
        "VNPE_NutrientPasteFeeder",
        "EM_MilkContainer",
        "EM_MilkTap",
        "EM_HumanMilkTap"
    ];

    public static bool IsExcludedPumpBackBuilding(string? buildingDefName)
    {
        return string.Equals(buildingDefName, "VNPE_NutrientPasteFeeder", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsValidPipeAccessBuilding(string? buildingDefName, bool hasResourceStorageComp = false)
    {
        if (string.IsNullOrWhiteSpace(buildingDefName))
        {
            return false;
        }

        // Explicitly reject non-transfer buildings that VENP/VEF may patch with CompResource
        if (string.Equals(buildingDefName, "GrowthVat", StringComparison.OrdinalIgnoreCase)
            || string.Equals(buildingDefName, "BiosculpterPod", StringComparison.OrdinalIgnoreCase)
            || buildingDefName.IndexOf("Pipe", StringComparison.OrdinalIgnoreCase) >= 0
            || buildingDefName.IndexOf("Valve", StringComparison.OrdinalIgnoreCase) >= 0
            || buildingDefName.IndexOf("Grinder", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return false;
        }

        if (hasResourceStorageComp)
        {
            return true;
        }

        for (int i = 0; i < KnownAccessBuildingDefNames.Length; i++)
        {
            if (string.Equals(KnownAccessBuildingDefNames[i], buildingDefName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static PipeTransferDecision PlanTransfer(
        bool isCoolingDown,
        bool isExcludedPumpBackTarget,
        bool isRefrigeratedNet,
        bool tankHasRefrigeration,
        bool? tankAllowPullOverride,
        bool hasHigherPriorityImmediateDestination,
        int tankExtractableUnitsForNet,
        int tankCanAddUnitsOfNetFluid,
        float netLiveStored,
        float netAvailableCapacity,
        int tankFillPriority,
        int netImplicitPriority = DefaultPipeNetImplicitPriority,
        int minTransferUnits = DefaultMinTransferUnits,
        bool isForced = false,
        int tankTotalStoredUnitsOfNetFluid = 0,
        int immediateDestinationFreeUnits = int.MaxValue)
    {
        if (isCoolingDown && !isForced)
        {
            return new PipeTransferDecision(PipeTransferDirection.None, 0);
        }

        int minUnits = isForced ? 1 : Math.Max(1, minTransferUnits);
        int netFreeUnits = float.IsFinite(netAvailableCapacity) ? (int)MathF.Floor(MathF.Max(0f, netAvailableCapacity)) : 0;
        int netStoredUnits = float.IsFinite(netLiveStored) ? (int)MathF.Floor(MathF.Max(0f, netLiveStored)) : 0;

        // 1. Pump from lower-priority/disallowed chamber(s) back into PipeNet (excluding auto-ejecting Feeder)
        if (!isExcludedPumpBackTarget
            && tankExtractableUnitsForNet >= minUnits
            && netFreeUnits >= minUnits)
        {
            int units = Math.Min(tankExtractableUnitsForNet, netFreeUnits);
            return new PipeTransferDecision(PipeTransferDirection.PumpIntoNet, units);
        }

        // 1b. When explicitly forced at equal/lower fill priority (e.g. default Normal tank vs Normal net),
        // pump stored fluid into the net if the tank currently holds fluid and the net accepts it.
        if (isForced
            && !isExcludedPumpBackTarget
            && tankFillPriority <= netImplicitPriority
            && tankTotalStoredUnitsOfNetFluid >= minUnits
            && netFreeUnits >= minUnits)
        {
            int units = Math.Min(tankTotalStoredUnitsOfNetFluid, netFreeUnits);
            return new PipeTransferDecision(PipeTransferDirection.PumpIntoNet, units);
        }

        // 2. Fill tank from PipeNet (respecting anti-spoilage guard & independent fill priority;
        // forced right-click honors explicit player intent even at equal priority or on refrigerated nets;
        // on-demand pull without passive authorization is capped to actual immediate destination free space).
        if (tankCanAddUnitsOfNetFluid >= minUnits && netStoredUnits >= minUnits)
        {
            if (isForced)
            {
                int units = Math.Min(tankCanAddUnitsOfNetFluid, netStoredUnits);
                return new PipeTransferDecision(PipeTransferDirection.FillFromNet, units);
            }

            bool passivePullAllowed = !isRefrigeratedNet
                || LiquidFilterRules.CanPullFromRefrigeratedPipeNet(
                    tankHasRefrigeration,
                    tankAllowPullOverride,
                    isOnDemandForImmediateDispense: false);

            if (passivePullAllowed && tankFillPriority > netImplicitPriority)
            {
                int units = Math.Min(tankCanAddUnitsOfNetFluid, netStoredUnits);
                return new PipeTransferDecision(PipeTransferDirection.FillFromNet, units);
            }

            int onDemandCap = hasHigherPriorityImmediateDestination ? Math.Max(0, immediateDestinationFreeUnits) : 0;
            bool onDemandPullAllowed = !isRefrigeratedNet
                || LiquidFilterRules.CanPullFromRefrigeratedPipeNet(
                    tankHasRefrigeration,
                    tankAllowPullOverride,
                    isOnDemandForImmediateDispense: true);

            if (onDemandPullAllowed && onDemandCap >= minUnits)
            {
                int units = Math.Min(Math.Min(tankCanAddUnitsOfNetFluid, netStoredUnits), onDemandCap);
                return new PipeTransferDecision(PipeTransferDirection.FillFromNet, units);
            }
        }

        // 3. Forced fallback: if a higher-priority tank cannot fill (already full or net empty),
        // allow an explicit right-click to pump stored fluid back into the net.
        if (isForced
            && !isExcludedPumpBackTarget
            && tankTotalStoredUnitsOfNetFluid >= minUnits
            && netFreeUnits >= minUnits)
        {
            int units = Math.Min(tankTotalStoredUnitsOfNetFluid, netFreeUnits);
            return new PipeTransferDecision(PipeTransferDirection.PumpIntoNet, units);
        }

        return new PipeTransferDecision(PipeTransferDirection.None, 0);
    }
}

public sealed class PipeNetCooldownTracker
{
    private const int PruneThreshold = 128;

    private readonly Dictionary<(int PawnId, int NetKey), int> _lastTransferTick = new();
    private readonly List<(int PawnId, int NetKey)> _pruneBuffer = new();
    private readonly int _cooldownTicks;

    public PipeNetCooldownTracker(int cooldownTicks = PipeNetTransferRules.DefaultCooldownTicks)
    {
        _cooldownTicks = Math.Max(1, cooldownTicks);
    }

    public bool IsCoolingDown(int pawnId, int netKey, int currentTick)
    {
        (int, int) key = (pawnId, netKey);
        if (!_lastTransferTick.TryGetValue(key, out int lastTick))
        {
            return false;
        }

        int elapsed = currentTick - lastTick;
        if (elapsed < 0 || elapsed >= _cooldownTicks)
        {
            _lastTransferTick.Remove(key);
            return false;
        }

        return true;
    }

    public void RecordTransfer(int pawnId, int netKey, int currentTick)
    {
        if (_lastTransferTick.Count >= PruneThreshold)
        {
            PruneExpired(currentTick);
        }

        _lastTransferTick[(pawnId, netKey)] = currentTick;
    }

    public void PruneExpired(int currentTick)
    {
        _pruneBuffer.Clear();
        foreach (KeyValuePair<(int PawnId, int NetKey), int> kvp in _lastTransferTick)
        {
            int elapsed = currentTick - kvp.Value;
            if (elapsed < 0 || elapsed >= _cooldownTicks)
            {
                _pruneBuffer.Add(kvp.Key);
            }
        }

        for (int i = 0; i < _pruneBuffer.Count; i++)
        {
            _lastTransferTick.Remove(_pruneBuffer[i]);
        }
    }

    public void Clear()
    {
        _lastTransferTick.Clear();
    }
}
