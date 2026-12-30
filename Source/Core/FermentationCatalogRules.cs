using System;
using System.Collections.Generic;

namespace HumanTanker.Core;

public readonly record struct FermentationRecipe(
    string InputDefName,
    string OutputDefName,
    float BaseDays,
    float YieldRatio,
    bool IsVanillaSeed = false);

/// <summary>
/// Pure domain registry and math for tank fermentation recipes (vanilla Wort -> Beer seed
/// plus startup-discovered modded alcohol/fermentation framework conversions).
/// </summary>
public sealed class FermentationRegistry
{
    public const float VanillaFermentationDays = 6f;
    public const float MinProcessDays = 0.25f;
    public const float MaxProcessDays = 360f;

    private readonly Dictionary<string, FermentationRecipe> _recipes = new(StringComparer.Ordinal);

    public FermentationRegistry()
    {
        _recipes["Wort"] = new FermentationRecipe("Wort", "Beer", VanillaFermentationDays, 1f, IsVanillaSeed: true);
    }

    public int Count => _recipes.Count;

    public bool TryRegister(
        FermentationRecipe recipe,
        bool inputIsStorableLiquid,
        bool outputIsStorableLiquid,
        bool outputIsIngestible,
        bool requiresPower,
        bool isMultiIngredient)
    {
        if (string.IsNullOrWhiteSpace(recipe.InputDefName)
            || string.IsNullOrWhiteSpace(recipe.OutputDefName)
            || string.Equals(recipe.InputDefName, recipe.OutputDefName, StringComparison.Ordinal))
        {
            return false;
        }

        if (!inputIsStorableLiquid || !outputIsStorableLiquid || !outputIsIngestible)
        {
            return false;
        }

        if (requiresPower || isMultiIngredient)
        {
            return false;
        }

        if (!float.IsFinite(recipe.BaseDays) || recipe.BaseDays < MinProcessDays || recipe.BaseDays > MaxProcessDays)
        {
            return false;
        }

        if (!float.IsFinite(recipe.YieldRatio) || recipe.YieldRatio <= 0f || recipe.YieldRatio > 100f)
        {
            return false;
        }

        if (_recipes.ContainsKey(recipe.InputDefName))
        {
            return false;
        }

        // Prevent multi-step cycles (A -> B -> ... -> A) while still allowing valid multi-stage chains (Mash -> Whiskey -> DoubleWhiskey)
        string cursor = recipe.OutputDefName;
        int steps = 0;
        int maxSteps = _recipes.Count + 1;
        while (steps <= maxSteps && _recipes.TryGetValue(cursor, out FermentationRecipe next))
        {
            if (string.Equals(next.OutputDefName, recipe.InputDefName, StringComparison.Ordinal))
            {
                return false;
            }

            cursor = next.OutputDefName;
            steps++;
        }

        _recipes[recipe.InputDefName] = recipe;
        return true;
    }

    public bool IsFermentable(string? inputDefName)
    {
        return !string.IsNullOrWhiteSpace(inputDefName) && _recipes.ContainsKey(inputDefName!);
    }

    public bool TryGetRecipe(string? inputDefName, out FermentationRecipe recipe)
    {
        if (!string.IsNullOrWhiteSpace(inputDefName) && _recipes.TryGetValue(inputDefName!, out recipe))
        {
            return true;
        }

        recipe = default;
        return false;
    }

    /// <summary>
    /// Scales a recipe's base duration proportionally to the player's configured FermentationDays setting
    /// (relative to vanilla's 6-day fermentation baseline).
    /// </summary>
    public static float ComputeEffectiveDays(FermentationRecipe recipe, float configuredVanillaDays)
    {
        float safeBase = float.IsFinite(recipe.BaseDays) && recipe.BaseDays > 0f
            ? recipe.BaseDays
            : VanillaFermentationDays;
        float safeConfigured = float.IsFinite(configuredVanillaDays) && configuredVanillaDays > 0f
            ? configuredVanillaDays
            : VanillaFermentationDays;

        if (recipe.IsVanillaSeed)
        {
            return Math.Clamp(safeConfigured, MinProcessDays, MaxProcessDays);
        }

        float scale = safeConfigured / VanillaFermentationDays;
        return Math.Clamp(safeBase * scale, MinProcessDays, MaxProcessDays);
    }

    public static int ComputeOutputCount(int inputCount, float yieldRatio)
    {
        if (inputCount <= 0 || !float.IsFinite(yieldRatio) || yieldRatio <= 0f)
        {
            return 0;
        }

        int scaled = (int)MathF.Round(inputCount * yieldRatio);
        return Math.Max(1, scaled);
    }
}
