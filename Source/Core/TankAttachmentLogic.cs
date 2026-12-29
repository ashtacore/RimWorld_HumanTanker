using System;

namespace HumanTanker.Core;

public enum TankAttachmentKind
{
    AutoFeed,
    Refrigeration,
    CompressionValve,
    Fermentation
}

public readonly record struct FermentationStepResult(float NewProgress, bool Completed);

public static class TankAttachmentLogic
{
    public const int TicksPerDay = 60000;

    public static bool CanInstallAttachment(bool hasTank, bool alreadyHasAttachment)
    {
        return hasTank && !alreadyHasAttachment;
    }

    public static bool ShouldAutoFeed(
        bool hasAutoFeed,
        float currentFoodFraction,
        float threshold,
        bool isDead)
    {
        if (!hasAutoFeed || isDead)
        {
            return false;
        }

        if (!float.IsFinite(currentFoodFraction) || !float.IsFinite(threshold))
        {
            return false;
        }

        return currentFoodFraction <= Math.Clamp(threshold, 0.10f, 0.80f);
    }

    public static float ComputeAutoFeedNutritionWanted(float currentFood, float maxFood)
    {
        if (!float.IsFinite(currentFood) || !float.IsFinite(maxFood) || maxFood <= 0f)
        {
            return 0f;
        }

        return MathF.Max(0f, maxFood - MathF.Max(0f, currentFood));
    }

    public static float ComputeRefrigeratedComfyTempShift(TankSettingsModel settings, bool hasRefrigeration)
    {
        if (!hasRefrigeration)
        {
            return 0f;
        }

        return Math.Clamp(
            float.IsFinite(settings.RefrigeratedComfyTempShift) ? settings.RefrigeratedComfyTempShift : 0f,
            0f,
            25f);
    }

    public static FermentationStepResult AdvanceFermentation(
        float currentProgress,
        int elapsedTicks,
        float fermentationDays,
        bool hasFermentation,
        bool hasFermentableContent)
    {
        if (!hasFermentation || !hasFermentableContent)
        {
            return new FermentationStepResult(0f, false);
        }

        if (elapsedTicks <= 0 || !float.IsFinite(fermentationDays) || fermentationDays <= 0f)
        {
            float safeProgress = float.IsFinite(currentProgress) ? Math.Clamp(currentProgress, 0f, 1f) : 0f;
            return new FermentationStepResult(safeProgress, false);
        }

        float baseProgress = float.IsFinite(currentProgress) ? Math.Clamp(currentProgress, 0f, 1f) : 0f;
        float delta = elapsedTicks / (fermentationDays * TicksPerDay);
        float next = baseProgress + delta;
        if (next >= 1f)
        {
            return new FermentationStepResult(0f, true);
        }

        return new FermentationStepResult(next, false);
    }
}
