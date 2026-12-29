using System;

namespace HumanTanker.Core;

public static class LiquidFilterRules
{
    private static readonly string[] BuiltInLiquidDefNames =
    [
        "Chemfuel",
        "Milk",
        "MealNutrientPaste",
        "Wort",
        "Beer",
        "HemogenPack",
        "EM_HumanMilk"
    ];

    private static readonly string[] LiquidKeywords =
    [
        "milk",
        "chemfuel",
        "fuel",
        "paste",
        "wort",
        "beer",
        "ale",
        "wine",
        "juice",
        "tea",
        "coffee",
        "soda",
        "water",
        "nectar",
        "liquor",
        "vodka",
        "whiskey",
        "rum",
        "sake",
        "cider",
        "mead",
        "hemogen",
        "broth",
        "soup",
        "syrup",
        "oil"
    ];

    public static bool IsBuiltInLiquid(string? defName)
    {
        if (string.IsNullOrWhiteSpace(defName))
        {
            return false;
        }

        for (int i = 0; i < BuiltInLiquidDefNames.Length; i++)
        {
            if (string.Equals(BuiltInLiquidDefNames[i], defName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsStorableLiquid(
        string? defName,
        string? label,
        bool isItemCategory,
        bool isCorpseOrApparelOrWeapon,
        bool isFluidOrLiquorFoodType,
        bool hasDrinkIngestSound)
    {
        if (!isItemCategory || isCorpseOrApparelOrWeapon || string.IsNullOrWhiteSpace(defName))
        {
            return false;
        }

        if (IsBuiltInLiquid(defName))
        {
            return true;
        }

        if (isFluidOrLiquorFoodType || hasDrinkIngestSound)
        {
            return true;
        }

        string combined = $"{defName} {label ?? string.Empty}";
        for (int i = 0; i < LiquidKeywords.Length; i++)
        {
            if (combined.IndexOf(LiquidKeywords[i], StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    public static bool CanPullFromRefrigeratedPipeNet(
        bool hasRefrigeration,
        bool allowPullOverride,
        bool isOnDemandForImmediateDispense)
    {
        return hasRefrigeration || allowPullOverride || isOnDemandForImmediateDispense;
    }
}
