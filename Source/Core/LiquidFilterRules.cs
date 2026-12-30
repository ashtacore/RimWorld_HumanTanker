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

    private static readonly string[] LiquidKeywordTokens =
    [
        "milk",
        "chemfuel",
        "fuel",
        "paste",
        "wort",
        "must",
        "mash",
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
        "tequila",
        "gin",
        "brandy",
        "moonshine",
        "rum",
        "sake",
        "cider",
        "mead",
        "brew",
        "elixir",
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
        bool isStorableItem,
        bool isExcludedCategory,
        bool isFluidOrLiquorFoodType,
        bool hasDrinkIngestSound)
    {
        if (!isStorableItem || isExcludedCategory || string.IsNullOrWhiteSpace(defName))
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

        return ContainsLiquidToken(defName) || ContainsLiquidToken(label);
    }

    public static bool CanPullFromRefrigeratedPipeNet(
        bool hasRefrigeration,
        bool? allowPullOverride,
        bool isOnDemandForImmediateDispense)
    {
        if (isOnDemandForImmediateDispense)
        {
            return true;
        }

        return allowPullOverride ?? hasRefrigeration;
    }

    private static bool ContainsLiquidToken(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        int i = 0;
        int len = text.Length;
        while (i < len)
        {
            while (i < len && !char.IsLetter(text[i]))
            {
                i++;
            }

            if (i >= len)
            {
                break;
            }

            int start = i;
            i++;
            while (i < len && char.IsLetter(text[i]))
            {
                // Split CamelCase boundaries (e.g., "RawMilk" -> "Raw", "Milk")
                if (char.IsUpper(text[i]) && char.IsLower(text[i - 1]))
                {
                    break;
                }

                i++;
            }

            ReadOnlySpan<char> token = text.AsSpan(start, i - start);
            for (int k = 0; k < LiquidKeywordTokens.Length; k++)
            {
                if (token.Equals(LiquidKeywordTokens[k].AsSpan(), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
