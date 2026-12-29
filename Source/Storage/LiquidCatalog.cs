using System;
using System.Collections.Generic;
using HumanTanker.Core;
using RimWorld;
using Verse;

namespace HumanTanker.Storage;

public static class LiquidCatalog
{
    private static ThingFilter? _parentFilter;
    private static StorageSettings? _parentSettings;
    private static HashSet<ThingDef>? _liquidDefs;

    public static ThingFilter ParentFilter
    {
        get
        {
            EnsureInitialized();
            return _parentFilter!;
        }
    }

    public static StorageSettings ParentSettings
    {
        get
        {
            EnsureInitialized();
            return _parentSettings!;
        }
    }

    public static bool IsStorableLiquid(ThingDef? def)
    {
        if (def == null)
        {
            return false;
        }

        EnsureInitialized();
        return _liquidDefs!.Contains(def);
    }

    public static void ResetCache()
    {
        _parentFilter = null;
        _parentSettings = null;
        _liquidDefs = null;
    }

    private static void EnsureInitialized()
    {
        if (_parentFilter != null && _parentSettings != null && _liquidDefs != null)
        {
            return;
        }

        ThingFilter filter = new();
        HashSet<ThingDef> defs = new();
        List<ThingDef> allDefs = DefDatabase<ThingDef>.AllDefsListForReading;

        for (int i = 0; i < allDefs.Count; i++)
        {
            ThingDef def = allDefs[i];
            if (def == null || def.BaseMass <= 0f)
            {
                continue;
            }

            bool isItem = def.category == ThingCategory.Item && !def.IsBlueprint && !def.IsFrame;
            bool isExcluded = def.IsCorpse || def.IsApparel || def.IsWeapon || def.IsBuildingArtificial || def.IsArt;
            bool isFluidFood = def.ingestible != null
                && ((def.ingestible.foodType & (FoodTypeFlags.Fluid | FoodTypeFlags.Liquor)) != 0);
            bool hasDrinkSound = def.ingestible?.ingestSound != null
                && string.Equals(def.ingestible.ingestSound.defName, "Ingest_Beer", StringComparison.OrdinalIgnoreCase);

            if (LiquidFilterRules.IsStorableLiquid(
                    def.defName,
                    def.label,
                    isItem,
                    isExcluded,
                    isFluidFood,
                    hasDrinkSound))
            {
                filter.SetAllow(def, true);
                defs.Add(def);
            }
        }

        StorageSettings settings = new();
        settings.filter.CopyAllowancesFrom(filter);

        _parentFilter = filter;
        _parentSettings = settings;
        _liquidDefs = defs;
    }
}
