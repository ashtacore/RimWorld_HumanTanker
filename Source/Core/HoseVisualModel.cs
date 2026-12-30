using System;

namespace HumanTanker.Core;

public readonly record struct HoseColor(float R, float G, float B, float A = 0.92f);

public readonly record struct Point2D(float X, float Z);

public static class HoseVisualModel
{
    public const float DefaultMaxHoseReachSquared = 9f; // 3 tiles
    public const int DefaultSegmentCount = 6;

    public static HoseColor GetLiquidColor(string? liquidDefName)
    {
        if (string.IsNullOrWhiteSpace(liquidDefName))
        {
            return new HoseColor(0.65f, 0.78f, 0.85f);
        }

        if (string.Equals(liquidDefName, "Chemfuel", StringComparison.OrdinalIgnoreCase))
        {
            return new HoseColor(0.95f, 0.72f, 0.16f);
        }

        if (string.Equals(liquidDefName, "Milk", StringComparison.OrdinalIgnoreCase)
            || string.Equals(liquidDefName, "EM_HumanMilk", StringComparison.OrdinalIgnoreCase)
            || liquidDefName.IndexOf("Milk", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return new HoseColor(0.96f, 0.95f, 0.90f);
        }

        if (string.Equals(liquidDefName, "MealNutrientPaste", StringComparison.OrdinalIgnoreCase)
            || liquidDefName.IndexOf("Paste", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return new HoseColor(0.66f, 0.72f, 0.56f);
        }

        if (string.Equals(liquidDefName, "Wort", StringComparison.OrdinalIgnoreCase))
        {
            return new HoseColor(0.82f, 0.62f, 0.22f);
        }

        if (string.Equals(liquidDefName, "Beer", StringComparison.OrdinalIgnoreCase))
        {
            return new HoseColor(0.88f, 0.68f, 0.18f);
        }

        if (string.Equals(liquidDefName, "HemogenPack", StringComparison.OrdinalIgnoreCase)
            || liquidDefName.IndexOf("Hemogen", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            return new HoseColor(0.78f, 0.12f, 0.16f);
        }

        return new HoseColor(0.65f, 0.78f, 0.85f);
    }

    public static bool IsTankHoseJob(string? jobDefName)
    {
        if (string.IsNullOrWhiteSpace(jobDefName))
        {
            return false;
        }

        return string.Equals(jobDefName, "HumanTanker_FillTank", StringComparison.Ordinal)
            || string.Equals(jobDefName, "HumanTanker_DispenseTank", StringComparison.Ordinal)
            || string.Equals(jobDefName, "HumanTanker_RefuelFromTank", StringComparison.Ordinal)
            || string.Equals(jobDefName, "HumanTanker_DrawFromVat", StringComparison.Ordinal)
            || string.Equals(jobDefName, "HumanTanker_FillFromPipeNet", StringComparison.Ordinal)
            || string.Equals(jobDefName, "HumanTanker_PumpToPipeNet", StringComparison.Ordinal)
            || string.Equals(jobDefName, "HumanTanker_FeedFromTanker", StringComparison.Ordinal)
            || string.Equals(jobDefName, "HumanTanker_FeedOtherFromTank", StringComparison.Ordinal)
            || string.Equals(jobDefName, "HumanTanker_RefuelFromVat", StringComparison.Ordinal)
            || string.Equals(jobDefName, "Milk", StringComparison.Ordinal)
            || string.Equals(jobDefName, "EqualMilking_Milk", StringComparison.Ordinal);
    }

    public static bool ShouldRenderHose(
        bool pawnHasTankOrVatTarget,
        string? jobDefName,
        bool isInActiveTransferToil,
        bool pawnIsMoving,
        float distanceSquared,
        float maxReachSquared = DefaultMaxHoseReachSquared)
    {
        if (!pawnHasTankOrVatTarget || !isInActiveTransferToil || pawnIsMoving || !IsTankHoseJob(jobDefName))
        {
            return false;
        }

        return float.IsFinite(distanceSquared) && distanceSquared >= 0f && distanceSquared <= maxReachSquared;
    }

    public static Point2D ComputeSagControlPoint(Point2D start, Point2D end, float sag = 0.28f)
    {
        float midX = (start.X + end.X) * 0.5f;
        float midZ = (start.Z + end.Z) * 0.5f - sag;
        return new Point2D(midX, midZ);
    }

    public static Point2D EvaluateQuadraticBezier(Point2D p0, Point2D p1, Point2D p2, float t)
    {
        float clamped = Math.Clamp(float.IsFinite(t) ? t : 0f, 0f, 1f);
        float u = 1f - clamped;
        float x = u * u * p0.X + 2f * u * clamped * p1.X + clamped * clamped * p2.X;
        float z = u * u * p0.Z + 2f * u * clamped * p1.Z + clamped * clamped * p2.Z;
        return new Point2D(x, z);
    }
}
