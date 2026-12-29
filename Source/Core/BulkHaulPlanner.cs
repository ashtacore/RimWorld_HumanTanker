using System;
using System.Collections.Generic;

namespace HumanTanker.Core;

public readonly record struct HaulSourceCandidate(
    int Index,
    float DistanceSquared,
    float UnitLiters,
    int StackCount);

public static class BulkHaulPlanner
{
    public const int MinTransferTicks = 20;
    public const int MaxTransferTicks = 240;

    public static int ComputeTransferDurationTicks(float litersTransferred, bool isPlumbingSourceOrDest = false)
    {
        float safeLiters = float.IsFinite(litersTransferred) ? MathF.Max(0f, litersTransferred) : 0f;
        float raw = isPlumbingSourceOrDest
            ? 15f + safeLiters * 3f
            : 25f + safeLiters * 6f;

        return Math.Clamp((int)MathF.Round(raw), MinTransferTicks, MaxTransferTicks);
    }

    public static int ComputeRefuelDurationTicks(int vanillaRefuelTicks, float refuelSpeedMultiplier)
    {
        if (vanillaRefuelTicks <= 0)
        {
            return MinTransferTicks;
        }

        float mult = float.IsFinite(refuelSpeedMultiplier) ? Math.Clamp(refuelSpeedMultiplier, 1f, 4f) : 1f;
        return Math.Max(15, (int)MathF.Round(vanillaRefuelTicks / mult));
    }

    public static bool ShouldInterceptDirectCapture(
        bool hasTank,
        bool isIngestJob,
        bool liquidAllowedByTank,
        float remainingCapacityLiters)
    {
        if (!hasTank || isIngestJob || !liquidAllowedByTank)
        {
            return false;
        }

        return float.IsFinite(remainingCapacityLiters) && remainingCapacityLiters > 0f;
    }

    /// <summary>
    /// Selects nearest liquid stacks to fill remaining tank capacity in one multi-pickup pass.
    /// </summary>
    public static List<int> PlanBulkHaulIndices(
        float remainingCapacityLiters,
        IReadOnlyList<HaulSourceCandidate> candidates,
        int maxPickups = 8)
    {
        List<int> result = new();
        if (!float.IsFinite(remainingCapacityLiters) || remainingCapacityLiters <= 0f || candidates.Count == 0 || maxPickups <= 0)
        {
            return result;
        }

        List<HaulSourceCandidate> sorted = new(candidates.Count);
        for (int i = 0; i < candidates.Count; i++)
        {
            if (candidates[i].StackCount > 0 && candidates[i].UnitLiters > 0f)
            {
                sorted.Add(candidates[i]);
            }
        }

        sorted.Sort((a, b) => a.DistanceSquared.CompareTo(b.DistanceSquared));

        float remaining = remainingCapacityLiters;
        for (int i = 0; i < sorted.Count && result.Count < maxPickups; i++)
        {
            HaulSourceCandidate candidate = sorted[i];
            int fitUnits = TankMath.ComputeMaxUnitsForCapacity(remaining, candidate.UnitLiters);
            if (fitUnits <= 0)
            {
                continue;
            }

            int take = Math.Min(candidate.StackCount, fitUnits);
            result.Add(candidate.Index);
            remaining = MathF.Max(0f, remaining - take * candidate.UnitLiters);
            if (remaining < TankMath.MinUnitLiters)
            {
                break;
            }
        }

        return result;
    }
}
