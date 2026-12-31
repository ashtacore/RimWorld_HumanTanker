using System;
using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using RimWorld;
using Verse;

namespace HumanTanker.Storage;

public static class LiquidCatalog
{
    private static ThingFilter? _parentFilter;
    private static StorageSettings? _parentSettings;
    private static HashSet<ThingDef>? _liquidDefs;
    private static List<ThingDef>? _liquidDefList;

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

    public static IReadOnlyList<ThingDef> LiquidDefs
    {
        get
        {
            EnsureInitialized();
            return _liquidDefList!;
        }
    }

    public static bool HasAnyAllowedLiquidOnMap(Map? map, Hediff_HumanTank? tank)
    {
        if (map == null || tank == null)
        {
            return false;
        }

        EnsureInitialized();
        List<ThingDef> defs = _liquidDefList!;
        for (int i = 0; i < defs.Count; i++)
        {
            ThingDef def = defs[i];
            if (tank.AllowsLiquid(def) && map.listerThings.ThingsOfDef(def).Count > 0)
            {
                return true;
            }
        }

        return false;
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
        _liquidDefList = null;
    }

    private static void EnsureInitialized()
    {
        if (_parentFilter != null && _parentSettings != null && _liquidDefs != null && _liquidDefList != null)
        {
            return;
        }

        ThingFilter filter = new()
        {
            allowedHitPointsConfigurable = false,
            allowedQualitiesConfigurable = false
        };
        HashSet<ThingDef> defs = new();
        List<ThingDef> defList = new();
        List<ThingDef> allDefs = DefDatabase<ThingDef>.AllDefsListForReading;

        for (int i = 0; i < allDefs.Count; i++)
        {
            ThingDef def = allDefs[i];
            if (def == null || def.BaseMass <= 0f)
            {
                continue;
            }

            bool isStorableItem = def.category == ThingCategory.Item
                && def.EverStorable(false)
                && !def.isUnfinishedThing
                && !def.IsBlueprint
                && !def.IsFrame;

            // Note: Vanilla Beer has melee bottle <tools>, making Beer.IsWeapon == true.
            // Allow ingestible bottles/drinks while excluding non-ingestible weapons, apparel, corpses, leather, and meat.
            bool isExcluded = def.IsCorpse
                || def.IsApparel
                || (def.IsWeapon && !def.IsIngestible)
                || def.IsBuildingArtificial
                || def.IsArt
                || def.IsLeather
                || def.IsMeat;

            bool isFluidFood = def.ingestible != null
                && ((def.ingestible.foodType & (FoodTypeFlags.Fluid | FoodTypeFlags.Liquor)) != 0);
            bool hasDrinkSound = def.ingestible?.ingestSound != null
                && string.Equals(def.ingestible.ingestSound.defName, "Ingest_Beer", StringComparison.OrdinalIgnoreCase);

            if (LiquidFilterRules.IsStorableLiquid(
                    def.defName,
                    def.label,
                    isStorableItem,
                    isExcluded,
                    isFluidFood,
                    hasDrinkSound))
            {
                filter.SetAllow(def, true);
                if (defs.Add(def))
                {
                    defList.Add(def);
                }
            }
        }

        StorageSettings settings = new();
        settings.filter.allowedHitPointsConfigurable = false;
        settings.filter.allowedQualitiesConfigurable = false;
        settings.filter.CopyAllowancesFrom(filter);

        _parentFilter = filter;
        _parentSettings = settings;
        _liquidDefs = defs;
        _liquidDefList = defList;
    }
}
