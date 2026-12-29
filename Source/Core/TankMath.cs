using System;

namespace HumanTanker.Core;

public static class TankMath
{
    public const float MinUnitLiters = 0.001f;
    public const float MinMoveSpeedFactor = 0.15f;
    public const float MinCarryCapacityFactor = 0.25f;

    public static float ComputeTotalCapacityLiters(
        TankSettingsModel settings,
        bool isDualTank,
        bool hasCompressionValve)
    {
        float capacity = settings.BaseCapacityLiters;
        if (isDualTank)
        {
            capacity *= settings.DualTankCapacityMultiplier;
        }

        if (hasCompressionValve)
        {
            capacity *= settings.CompressionValveMultiplier;
        }

        return MathF.Max(0f, capacity);
    }

    public static float ComputeEffectiveCapacityLiters(
        TankSettingsModel settings,
        bool isDualTank,
        bool hasCompressionValve,
        float capacityLimitFraction)
    {
        float clampedLimit = Math.Clamp(float.IsFinite(capacityLimitFraction) ? capacityLimitFraction : 1f, 0f, 1f);
        return ComputeTotalCapacityLiters(settings, isDualTank, hasCompressionValve) * clampedLimit;
    }

    public static float ComputeUnitLiters(float itemBaseMass)
    {
        if (!float.IsFinite(itemBaseMass) || itemBaseMass <= 0f)
        {
            return MinUnitLiters;
        }

        return MathF.Max(MinUnitLiters, itemBaseMass);
    }

    public static int ComputeMaxUnitsForCapacity(float availableLiters, float itemBaseMass)
    {
        if (!float.IsFinite(availableLiters) || availableLiters <= 0f)
        {
            return 0;
        }

        float unitLiters = ComputeUnitLiters(itemBaseMass);
        return (int)MathF.Floor((availableLiters + 1e-4f) / unitLiters);
    }

    public static float ComputeFillFraction(float storedLiters, float totalCapacityLiters)
    {
        if (!float.IsFinite(storedLiters) || !float.IsFinite(totalCapacityLiters) || totalCapacityLiters <= 0f)
        {
            return 0f;
        }

        return Math.Clamp(storedLiters / totalCapacityLiters, 0f, 1f);
    }

    public static float ComputeMoveSpeedFactor(TankSettingsModel settings, float fillFraction)
    {
        float f = Math.Clamp(float.IsFinite(fillFraction) ? fillFraction : 0f, 0f, 1f);
        float offset;
        if (f <= 0.25f)
        {
            offset = Lerp(settings.MoveSpeedAt0Pct, settings.MoveSpeedAt25Pct, f / 0.25f);
        }
        else if (f <= 0.50f)
        {
            offset = Lerp(settings.MoveSpeedAt25Pct, settings.MoveSpeedAt50Pct, (f - 0.25f) / 0.25f);
        }
        else if (f <= 0.75f)
        {
            offset = Lerp(settings.MoveSpeedAt50Pct, settings.MoveSpeedAt75Pct, (f - 0.50f) / 0.25f);
        }
        else
        {
            offset = Lerp(settings.MoveSpeedAt75Pct, settings.MoveSpeedAt100Pct, (f - 0.75f) / 0.25f);
        }

        return MathF.Max(MinMoveSpeedFactor, 1f + offset);
    }

    public static float ComputeCarryCapacityFactor(TankSettingsModel settings, float fillFraction)
    {
        float f = Math.Clamp(float.IsFinite(fillFraction) ? fillFraction : 0f, 0f, 1f);
        if (f <= 0.25f)
        {
            return 1f;
        }

        float t = (f - 0.25f) / 0.75f;
        float penalty = Math.Clamp(settings.CarryCapacityPenaltyAt100Pct, -0.75f, 0f);
        return Math.Clamp(1f + penalty * t, MinCarryCapacityFactor, 1f);
    }

    public static float ComputeCaravanMassContribution(TankSettingsModel settings, float storedLiters)
    {
        if (!float.IsFinite(storedLiters) || storedLiters <= 0f)
        {
            return 0f;
        }

        return storedLiters * Math.Clamp(settings.CaravanTankWeightFactor, 0f, 1f);
    }

    public static float ComputeEffectiveNutrition(
        TankSettingsModel settings,
        float rawNutrition,
        bool isAutoFeed)
    {
        if (!float.IsFinite(rawNutrition) || rawNutrition <= 0f)
        {
            return 0f;
        }

        if (isAutoFeed)
        {
            return rawNutrition;
        }

        float efficiency = Math.Clamp(1f - settings.FeedingEfficiencyPenalty, 0.1f, 1f);
        return rawNutrition * efficiency;
    }

    private static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
