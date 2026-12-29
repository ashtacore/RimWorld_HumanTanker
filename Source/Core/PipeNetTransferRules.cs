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

    public static bool IsExcludedPumpBackBuilding(string? buildingDefName)
    {
        return string.Equals(buildingDefName, "VNPE_NutrientPasteFeeder", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsValidPipeAccessBuilding(string? buildingDefName)
    {
        if (string.IsNullOrWhiteSpace(buildingDefName))
        {
            return false;
        }

        // Exclude bare pipes, valves, and grinders as manual pawn transfer points
        if (buildingDefName.IndexOf("Pipe", StringComparison.OrdinalIgnoreCase) >= 0
            || buildingDefName.IndexOf("Valve", StringComparison.OrdinalIgnoreCase) >= 0
            || buildingDefName.IndexOf("Grinder", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return false;
        }

        return true;
    }

    public static PipeTransferDecision PlanTransfer(
        bool isCoolingDown,
        bool isExcludedPumpBackTarget,
        bool isRefrigeratedNet,
        bool tankHasRefrigeration,
        bool? tankAllowPullOverride,
        bool hasHigherPriorityImmediateDestination,
        int tankStoredUnitsOfNetFluid,
        int tankCanAddUnitsOfNetFluid,
        float netLiveStored,
        float netAvailableCapacity,
        int tankPriority,
        int netImplicitPriority = DefaultPipeNetImplicitPriority,
        int minTransferUnits = DefaultMinTransferUnits)
    {
        if (isCoolingDown)
        {
            return new PipeTransferDecision(PipeTransferDirection.None, 0);
        }

        int minUnits = Math.Max(1, minTransferUnits);
        int netFreeUnits = float.IsFinite(netAvailableCapacity) ? (int)MathF.Floor(MathF.Max(0f, netAvailableCapacity)) : 0;
        int netStoredUnits = float.IsFinite(netLiveStored) ? (int)MathF.Floor(MathF.Max(0f, netLiveStored)) : 0;

        // 1. Pump from tank back into PipeNet when net wants fluid and target is not an auto-ejecting Feeder
        if (!isExcludedPumpBackTarget
            && tankStoredUnitsOfNetFluid >= minUnits
            && netFreeUnits >= minUnits
            && netImplicitPriority > tankPriority)
        {
            int units = Math.Min(tankStoredUnitsOfNetFluid, netFreeUnits);
            return new PipeTransferDecision(PipeTransferDirection.PumpIntoNet, units);
        }

        // 2. Fill tank from PipeNet (respecting anti-spoilage guard for refrigerated/powered PipeNets)
        if (tankCanAddUnitsOfNetFluid >= minUnits && netStoredUnits >= minUnits)
        {
            bool pullAllowed = !isRefrigeratedNet
                || LiquidFilterRules.CanPullFromRefrigeratedPipeNet(
                    tankHasRefrigeration,
                    tankAllowPullOverride,
                    hasHigherPriorityImmediateDestination);

            if (pullAllowed && (tankPriority > netImplicitPriority || hasHigherPriorityImmediateDestination))
            {
                int units = Math.Min(tankCanAddUnitsOfNetFluid, netStoredUnits);
                return new PipeTransferDecision(PipeTransferDirection.FillFromNet, units);
            }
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
