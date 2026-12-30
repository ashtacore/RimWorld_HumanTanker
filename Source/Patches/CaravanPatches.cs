using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using HarmonyLib;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Mod;
using HumanTanker.Storage;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace HumanTanker.Patches;

/// <summary>
/// Scoped projection and routing helper for Dialog_FormCaravan and formed Caravans (Issue #14).
/// </summary>
internal static class CaravanProjectionContext
{
    private static readonly Func<Dialog_FormCaravan, Map?>? GetFormCaravanMap = CreateFieldGetter<Dialog_FormCaravan, Map?>("map");
    private static readonly Func<Dialog_FormCaravan, bool>? GetMassUsageDirty = CreateFieldGetter<Dialog_FormCaravan, bool>("massUsageDirty");
    private static readonly Func<Dialog_FormCaravan, bool>? GetMassCapacityDirty = CreateFieldGetter<Dialog_FormCaravan, bool>("massCapacityDirty");
    private static readonly Func<Dialog_FormCaravan, bool>? GetDaysWorthOfFoodDirty = CreateFieldGetter<Dialog_FormCaravan, bool>("daysWorthOfFoodDirty");
    private static readonly Func<Dialog_FormCaravan, bool>? GetTilesPerDayDirty = CreateFieldGetter<Dialog_FormCaravan, bool>("tilesPerDayDirty");
    private static readonly Func<Dialog_FormCaravan, bool>? GetTicksToArriveDirty = CreateFieldGetter<Dialog_FormCaravan, bool>("ticksToArriveDirty");
    private static readonly Func<Dialog_FormCaravan, PlanetTile>? GetDestinationTile = CreateFieldGetter<Dialog_FormCaravan, PlanetTile>("destinationTile");
    private static readonly Func<Pawn_InventoryTracker, List<Thing>?>? GetUnpackedCaravanItems = CreateFieldGetter<Pawn_InventoryTracker, List<Thing>?>("unpackedCaravanItems");

    public static List<Thing>? TryGetUnpackedCaravanItems(Pawn_InventoryTracker? inv)
    {
        return inv != null && GetUnpackedCaravanItems != null ? GetUnpackedCaravanItems(inv) : null;
    }

    [ThreadStatic]
    private static CaravanProjectionResult? _activeProjection;

    [ThreadStatic]
    private static int _transporterDialogDepth;

    [ThreadStatic]
    private static int _makeCaravanDepth;

    [ThreadStatic]
    private static int _exitMapJoinDepth;

    [ThreadStatic]
    private static Dialog_FormCaravan? _activeSupplySelectionDialog;

    public static CaravanProjectionResult? Current => _activeProjection;
    public static bool IsInTransporterDialog => _transporterDialogDepth > 0;
    public static bool IsInMakeCaravan => _makeCaravanDepth > 0;
    public static bool IsInExitMapJoin => _exitMapJoinDepth > 0;
    public static Dialog_FormCaravan? ActiveSupplySelectionDialog => _activeSupplySelectionDialog;

    public static void EnterTransporterDialog() => _transporterDialogDepth++;

    public static void ExitTransporterDialog()
    {
        if (_transporterDialogDepth > 0)
        {
            _transporterDialogDepth--;
        }
    }

    public static void EnterMakeCaravan() => _makeCaravanDepth++;

    public static void ExitMakeCaravan()
    {
        if (_makeCaravanDepth > 0)
        {
            _makeCaravanDepth--;
        }
    }

    public static void EnterExitMapJoin() => _exitMapJoinDepth++;

    public static void ExitExitMapJoin()
    {
        if (_exitMapJoinDepth > 0)
        {
            _exitMapJoinDepth--;
        }
    }

    public static Dialog_FormCaravan? PushSupplySelectionDialog(Dialog_FormCaravan? dialog)
    {
        Dialog_FormCaravan? prev = _activeSupplySelectionDialog;
        _activeSupplySelectionDialog = dialog;
        return prev;
    }

    public static void PopSupplySelectionDialog(Dialog_FormCaravan? previous)
    {
        _activeSupplySelectionDialog = previous;
    }

    public static bool IsDialogGetterDirty(Dialog_FormCaravan? dialog, string? methodName)
    {
        if (dialog == null || string.IsNullOrEmpty(methodName))
        {
            return false;
        }

        return methodName switch
        {
            "get_MassUsage" => GetMassUsageDirty == null || GetMassUsageDirty(dialog),
            "get_MassCapacity" => GetMassCapacityDirty == null || GetMassCapacityDirty(dialog),
            "get_DaysWorthOfFood" => GetDaysWorthOfFoodDirty == null || GetDaysWorthOfFoodDirty(dialog),
            "get_TilesPerDay" => GetTilesPerDayDirty == null || GetTilesPerDayDirty(dialog),
            "get_TicksToArrive" => (GetTicksToArriveDirty == null || GetTicksToArriveDirty(dialog))
                && (GetDestinationTile == null || GetDestinationTile(dialog).Valid),
            _ => true
        };
    }

    public static PlanetTile GetTileForDialog(Dialog_FormCaravan? dialog)
    {
        if (dialog == null || GetFormCaravanMap == null)
        {
            return PlanetTile.Invalid;
        }

        Map? map = GetFormCaravanMap(dialog);
        return map != null ? map.Tile : PlanetTile.Invalid;
    }

    public static bool TryGetProjectedFill(int pawnId, out float fillFraction)
    {
        CaravanProjectionResult? current = _activeProjection;
        if (current != null && current.ProjectedFillFractionByPawnId.TryGetValue(pawnId, out fillFraction))
        {
            return true;
        }

        fillFraction = 0f;
        return false;
    }

    public static CaravanProjectionResult? Push(CaravanProjectionResult? projection)
    {
        CaravanProjectionResult? prev = _activeProjection;
        _activeProjection = projection;
        return prev;
    }

    public static void Pop(CaravanProjectionResult? previous)
    {
        _activeProjection = previous;
    }

    public static CaravanProjectionResult? BuildFromTransferables(List<TransferableOneWay>? transferables, PlanetTile tile)
    {
        if (transferables == null || transferables.Count == 0)
        {
            return null;
        }

        int ticksAbs = Find.TickManager?.TicksAbs ?? 0;
        List<Pawn> selectedPawns = new();
        bool hasLactatingFeeder = false;

        for (int i = 0; i < transferables.Count; i++)
        {
            TransferableOneWay? t = transferables[i];
            if (t == null || t.CountToTransfer <= 0 || !t.HasAnyThing || t.AnyThing is not Pawn)
            {
                continue;
            }

            int count = Math.Min(t.CountToTransfer, t.things.Count);
            for (int p = 0; p < count; p++)
            {
                if (t.things[p] is Pawn pawn)
                {
                    selectedPawns.Add(pawn);
                    if (!hasLactatingFeeder && IsLactatingFeeder(pawn))
                    {
                        hasLactatingFeeder = true;
                    }
                }
            }
        }

        if (selectedPawns.Count == 0)
        {
            return null;
        }

        List<Pawn> sharedCompanions = new();
        for (int i = 0; i < selectedPawns.Count; i++)
        {
            Pawn pawn = selectedPawns[i];
            if (!NeedsSharedCaravanFood(pawn, tile, ticksAbs, hasLactatingFeeder))
            {
                continue;
            }

            Hediff_HumanTank? t = TankUtility.TryGetTank(pawn);
            if (t == null || !t.HasAutoFeed)
            {
                sharedCompanions.Add(pawn);
            }
        }

        List<CaravanLiquidTransferItem> liquids = new();
        Dictionary<string, Thing> sampleByDefName = new(StringComparer.Ordinal);
        float nonLiquidFoodNutrition = 0f;

        for (int i = 0; i < transferables.Count; i++)
        {
            TransferableOneWay? t = transferables[i];
            if (t == null || t.CountToTransfer <= 0 || !t.HasAnyThing || t.AnyThing is Pawn)
            {
                continue;
            }

            ThingDef? def = t.ThingDef;
            if (def == null)
            {
                continue;
            }

            float unitNutrition = def.IsNutritionGivingIngestible ? def.ingestible.CachedNutrition : 0f;
            bool isNutritiousAutoFeed = IsNutritiousAutoFeedDef(def, unitNutrition);

            if (!LiquidCatalog.IsStorableLiquid(def))
            {
                if (unitNutrition > 0f
                    && !def.IsDrug
                    && def.ingestible.preferability != FoodPreferability.NeverForNutrition
                    && AnyPawnWillEat(sharedCompanions, t.AnyThing))
                {
                    nonLiquidFoodNutrition += unitNutrition * t.CountToTransfer;
                }

                continue;
            }

            sampleByDefName[def.defName] = t.AnyThing;
            bool isRottable = def.HasComp(typeof(CompRottable));
            float daysUntilRot = ComputeMinRotDaysFromTransferable(t, isRottable, tile);

            liquids.Add(new CaravanLiquidTransferItem(
                DefName: def.defName,
                UnitMass: def.BaseMass,
                UnitNutrition: unitNutrition,
                Count: t.CountToTransfer,
                IsNutritiousForAutoFeed: isNutritiousAutoFeed,
                IsRottable: isRottable,
                DaysUntilRot: daysUntilRot));
        }

        List<CaravanTankerSnapshot> tankers = new();
        float otherSharedEatersDaily = 0f;

        for (int i = 0; i < selectedPawns.Count; i++)
        {
            Pawn pawn = selectedPawns[i];
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            bool needsSharedFood = NeedsSharedCaravanFood(pawn, tile, ticksAbs, hasLactatingFeeder);
            float dailyNeed = needsSharedFood ? ComputeBaseDailyNutritionNeed(pawn) : 0f;

            if (tank != null)
            {
                tankers.Add(BuildSnapshot(pawn, tank, tile, needsSharedFood, dailyNeed, sampleByDefName));
            }
            else if (dailyNeed > 0f)
            {
                otherSharedEatersDaily += dailyNeed;
            }
        }

        if (tankers.Count == 0)
        {
            return null;
        }

        return CaravanProjectionModel.Simulate(
            tankers,
            liquids,
            HumanTankerMod.Settings,
            otherSharedEatersDailyNutrition: otherSharedEatersDaily,
            nonLiquidCaravanFoodNutrition: nonLiquidFoodNutrition);
    }

    public static CaravanTankerSnapshot BuildSnapshot(
        Pawn pawn,
        Hediff_HumanTank tank,
        PlanetTile tile,
        bool eatsSharedFood,
        float baseDailyNeed,
        Dictionary<string, Thing>? sampleByDefName = null)
    {
        List<TankFoodBatch>? existingBatches = null;
        if (tank.HasAutoFeed && eatsSharedFood)
        {
            existingBatches = new List<TankFoodBatch>(4);
            AccumulateTankNutritiousBatches(pawn, tank.ChamberA, tank.HasRefrigeration, tile, existingBatches);
            if (tank.IsDualTank)
            {
                AccumulateTankNutritiousBatches(pawn, tank.ChamberB, tank.HasRefrigeration, tile, existingBatches);
            }
        }

        StorageSettings settingsA = tank.GetStoreSettingsForChamber(0);
        StorageSettings settingsB = tank.GetStoreSettingsForChamber(1);

        return new CaravanTankerSnapshot
        {
            PawnId = pawn.thingIDNumber,
            TotalCapacityLiters = tank.TotalCapacityLiters,
            CapacityLimitFraction = tank.CapacityLimitFraction,
            IsDualTank = tank.IsDualTank,
            ChambersLinked = tank.ChambersLinked,
            HasAutoFeed = tank.HasAutoFeed,
            HasRefrigeration = tank.HasRefrigeration,
            EatsFood = eatsSharedFood,
            BaseDailyNutritionNeed = baseDailyNeed,
            ChamberALiquidDef = tank.ChamberALiquidDef?.defName,
            ChamberALiters = tank.StoredLitersA,
            ChamberAPriority = (int)settingsA.Priority,
            ChamberBLiquidDef = tank.ChamberBLiquidDef?.defName,
            ChamberBLiters = tank.StoredLitersB,
            ChamberBPriority = (int)settingsB.Priority,
            ExistingNutritiousBatches = existingBatches,
            AcceptsChamberA = defName =>
            {
                ThingDef? d = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                return d != null && settingsA.AllowedToAccept(d);
            },
            AcceptsChamberB = defName =>
            {
                ThingDef? d = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                return d != null && settingsB.AllowedToAccept(d);
            },
            WillAutoFeedEat = sampleByDefName == null
                ? null
                : defName =>
                {
                    if (!sampleByDefName.TryGetValue(defName, out Thing? sample) || sample == null || sample.Destroyed)
                    {
                        return false;
                    }

                    return FoodUtility.WillEat(pawn, sample, pawn, careIfNotAcceptableForTitle: false);
                }
        };
    }

    public static bool IsLactatingFeeder(Pawn pawn)
    {
        return pawn != null
            && !pawn.Dead
            && pawn.health?.hediffSet?.HasHediff(HediffDefOf.Lactating) == true;
    }

    public static bool NeedsSharedCaravanFood(Pawn pawn, PlanetTile tile, int ticksAbs, bool hasLactatingFeeder)
    {
        if (pawn == null || pawn.Dead || pawn.RaceProps?.EatsFood != true || pawn.needs?.food == null || pawn.Deathresting)
        {
            return false;
        }

        if (tile.Valid
            && VirtualPlantsUtility.CanEverEatVirtualPlants(pawn)
            && VirtualPlantsUtility.EnvironmentAllowsEatingVirtualPlantsAt(tile, ticksAbs))
        {
            return false;
        }

        if (hasLactatingFeeder && ChildcareUtility.CanSuckle(pawn, out _))
        {
            return false;
        }

        return true;
    }

    public static float ComputeBaseDailyNutritionNeed(Pawn pawn)
    {
        Need_Food? food = pawn.needs?.food;
        if (food == null || pawn.RaceProps?.EatsFood != true)
        {
            return 0f;
        }

        float fallPerTick = food.FoodFallPerTickAssumingCategory(HungerCategory.Fed, ignoreMalnutrition: true);
        return float.IsFinite(fallPerTick) && fallPerTick > 0f
            ? fallPerTick * GenDate.TicksPerDay
            : 0f;
    }

    public static bool IsNutritiousAutoFeedDef(ThingDef def, float unitNutrition)
    {
        return def.IsNutritionGivingIngestible
            && !def.IsDrug
            && def.ingestible.preferability != FoodPreferability.NeverForNutrition
            && !string.Equals(def.defName, "HemogenPack", StringComparison.Ordinal)
            && unitNutrition > 0f;
    }

    public static bool CanRouteCaravanItemIntoTank(Pawn pawn, Hediff_HumanTank tank, Thing item, bool allowFoodSiphon = true)
    {
        if (pawn == null || tank == null || item == null || item.Destroyed || item.stackCount <= 0)
        {
            return false;
        }

        if (!LiquidCatalog.IsStorableLiquid(item.def) || tank.EstimateCanAddCount(item.def, 1) <= 0)
        {
            return false;
        }

        float unitNutrition = item.def.IsNutritionGivingIngestible ? item.def.ingestible.CachedNutrition : 0f;
        if (IsNutritiousAutoFeedDef(item.def, unitNutrition))
        {
            // Never trap edible caravan food in a tank that cannot Auto-Feed on it on the world map;
            // during multi-pawn gathering, defer food siphoning to departure where the full companion
            // food reserve across all inventories is known.
            return allowFoodSiphon
                && tank.HasAutoFeed
                && pawn.RaceProps?.EatsFood == true
                && !pawn.Deathresting
                && FoodUtility.WillEat(pawn, item, pawn, careIfNotAcceptableForTitle: false);
        }

        return true;
    }

    public static bool HasNonAutoFeedEatersInLord(Lord? lord)
    {
        List<Pawn>? owned = lord?.ownedPawns;
        if (owned == null)
        {
            return true; // Fail closed when caravan Lord is unknown so companion food is never prematurely siphoned
        }

        if (owned.Count <= 1)
        {
            return false;
        }

        PlanetTile tile = lord!.Map != null ? lord.Map.Tile : PlanetTile.Invalid;
        int ticksAbs = Find.TickManager?.TicksAbs ?? 0;
        bool hasLactatingFeeder = false;
        for (int i = 0; i < owned.Count; i++)
        {
            if (IsLactatingFeeder(owned[i]))
            {
                hasLactatingFeeder = true;
                break;
            }
        }

        for (int i = 0; i < owned.Count; i++)
        {
            Pawn p = owned[i];
            if (!NeedsSharedCaravanFood(p, tile, ticksAbs, hasLactatingFeeder))
            {
                continue;
            }

            Hediff_HumanTank? tank = TankUtility.TryGetTank(p);
            if (tank == null || !tank.HasAutoFeed)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Moves compatible non-trapped liquid stacks from a pawn's backpack inventory into their own tank
    /// up to their configured capacity limit and liquid filter.
    /// </summary>
    public static bool RouteOwnInventoryLiquidsIntoTank(Pawn? pawn, bool allowFoodSiphon = true)
    {
        if (pawn?.inventory?.innerContainer == null)
        {
            return false;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null || tank.RemainingEffectiveCapacityLiters < TankMath.MinUnitLiters)
        {
            return false;
        }

        bool movedAny = false;
        ThingOwner<Thing> inv = pawn.inventory.innerContainer;
        for (int i = inv.Count - 1; i >= 0; i--)
        {
            Thing item = inv[i];
            if (item == null || !CanRouteCaravanItemIntoTank(pawn, tank, item, allowFoodSiphon))
            {
                continue;
            }

            if (tank.TryAddLiquid(item) > 0)
            {
                movedAny = true;
            }
        }

        return movedAny;
    }

    /// <summary>
    /// Tops up compatible caravanners' tanks from caravan inventories (pack animals & colonists)
    /// while respecting each tanker's capacity limit/filter and preserving non-AutoFeed companions'
    /// proportional food share so companions never starve on the world map.
    /// </summary>
    public static bool RouteCaravanLiquidsIntoTanks(Caravan? caravan, bool allowFoodSiphon = true)
    {
        if (caravan == null)
        {
            return false;
        }

        List<Pawn> pawns = caravan.PawnsListForReading;
        if (pawns == null || pawns.Count == 0)
        {
            return false;
        }

        int ticksAbs = Find.TickManager?.TicksAbs ?? 0;
        PlanetTile tile = caravan.Tile;
        bool hasLactatingFeeder = false;
        for (int i = 0; i < pawns.Count; i++)
        {
            if (IsLactatingFeeder(pawns[i]))
            {
                hasLactatingFeeder = true;
                break;
            }
        }

        List<(Pawn Pawn, Hediff_HumanTank Tank)> tankers = new();
        List<Pawn> sharedCompanions = new();
        float autoFeedDaily = 0f;
        float otherSharedDaily = 0f;
        float existingUsableAutoFeedTotal = 0f;

        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn p = pawns[i];
            if (p == null || p.Dead)
            {
                continue;
            }

            Hediff_HumanTank? tank = TankUtility.TryGetTank(p);
            bool needsFood = NeedsSharedCaravanFood(p, tile, ticksAbs, hasLactatingFeeder);
            float daily = needsFood ? ComputeBaseDailyNutritionNeed(p) : 0f;

            if (tank != null)
            {
                if (tank.HasAutoFeed)
                {
                    autoFeedDaily += daily;
                    if (needsFood && daily > 0f)
                    {
                        List<TankFoodBatch> existingBatches = new(4);
                        AccumulateTankNutritiousBatches(p, tank.ChamberA, tank.HasRefrigeration, tile, existingBatches);
                        if (tank.IsDualTank)
                        {
                            AccumulateTankNutritiousBatches(p, tank.ChamberB, tank.HasRefrigeration, tile, existingBatches);
                        }

                        existingUsableAutoFeedTotal += CaravanProjectionModel.ComputeUsableNutritionBeforeRot(existingBatches, daily);
                    }
                }
                else
                {
                    otherSharedDaily += daily;
                    if (needsFood)
                    {
                        sharedCompanions.Add(p);
                    }
                }

                if (tank.RemainingEffectiveCapacityLiters >= TankMath.MinUnitLiters)
                {
                    tankers.Add((p, tank));
                }
            }
            else
            {
                otherSharedDaily += daily;
                if (needsFood)
                {
                    sharedCompanions.Add(p);
                }
            }
        }

        if (tankers.Count == 0)
        {
            return false;
        }

        // Compute total shared caravan food nutrition edible by companions so animal-only feed (e.g. Hay)
        // never fools companion reserve math and already-stored tank nutrition is respected.
        float totalInventoryFoodNutrition = 0f;
        if (allowFoodSiphon)
        {
            for (int pIdx = 0; pIdx < pawns.Count; pIdx++)
            {
                ThingOwner<Thing>? inv = pawns[pIdx]?.inventory?.innerContainer;
                if (inv == null)
                {
                    continue;
                }

                for (int itemIdx = 0; itemIdx < inv.Count; itemIdx++)
                {
                    Thing item = inv[itemIdx];
                    if (item == null || item.Destroyed || item.stackCount <= 0 || !item.def.IsNutritionGivingIngestible)
                    {
                        continue;
                    }

                    float nut = item.def.ingestible.CachedNutrition;
                    if (nut <= 0f || item.def.IsDrug || item.def.ingestible.preferability == FoodPreferability.NeverForNutrition)
                    {
                        continue;
                    }

                    if (LiquidCatalog.IsStorableLiquid(item.def) || AnyPawnWillEat(sharedCompanions, item))
                    {
                        totalInventoryFoodNutrition += nut * item.stackCount;
                    }
                }
            }
        }

        float remainingSiphonableFoodNut = allowFoodSiphon
            ? CaravanProjectionModel.ComputeMaxSiphonableFoodNutrition(
                totalInventoryFoodNutrition,
                autoFeedDaily,
                otherSharedDaily,
                existingUsableAutoFeedTotal)
            : 0f;

        bool movedAny = false;
        for (int pIdx = 0; pIdx < pawns.Count; pIdx++)
        {
            ThingOwner<Thing>? inv = pawns[pIdx]?.inventory?.innerContainer;
            if (inv == null || inv.Count == 0)
            {
                continue;
            }

            for (int itemIdx = inv.Count - 1; itemIdx >= 0; itemIdx--)
            {
                Thing item = inv[itemIdx];
                if (item == null || item.Destroyed || item.stackCount <= 0 || !LiquidCatalog.IsStorableLiquid(item.def))
                {
                    continue;
                }

                float unitNutrition = item.def.IsNutritionGivingIngestible ? item.def.ingestible.CachedNutrition : 0f;
                bool isFood = IsNutritiousAutoFeedDef(item.def, unitNutrition);
                if (isFood && !allowFoodSiphon)
                {
                    continue;
                }

                for (int tIdx = 0; tIdx < tankers.Count && !item.Destroyed && item.stackCount > 0; tIdx++)
                {
                    (Pawn tankerPawn, Hediff_HumanTank tank) = tankers[tIdx];
                    if (!CanRouteCaravanItemIntoTank(tankerPawn, tank, item, allowFoodSiphon))
                    {
                        continue;
                    }

                    if (isFood && float.IsFinite(remainingSiphonableFoodNut))
                    {
                        int maxUnits = (int)MathF.Floor((remainingSiphonableFoodNut + 0.0001f) / unitNutrition);
                        if (maxUnits <= 0)
                        {
                            break;
                        }

                        if (maxUnits < item.stackCount)
                        {
                            Thing split = item.SplitOff(maxUnits);
                            int splitAdded = tank.TryAddLiquid(split);
                            if (splitAdded > 0)
                            {
                                movedAny = true;
                                remainingSiphonableFoodNut = MathF.Max(0f, remainingSiphonableFoodNut - splitAdded * unitNutrition);
                            }

                            if (!split.Destroyed && split.stackCount > 0 && split.holdingOwner == null)
                            {
                                inv.TryAdd(split, canMergeWithExistingStacks: true);
                            }

                            continue;
                        }
                    }

                    int added = tank.TryAddLiquid(item);
                    if (added > 0)
                    {
                        movedAny = true;
                        if (isFood && float.IsFinite(remainingSiphonableFoodNut))
                        {
                            remainingSiphonableFoodNut = MathF.Max(0f, remainingSiphonableFoodNut - added * unitNutrition);
                        }
                    }
                }
            }
        }

        return movedAny;
    }

    private static void AccumulateTankNutritiousBatches(
        Pawn pawn,
        ThingOwner<Thing> chamber,
        bool tankHasRefrigeration,
        PlanetTile tile,
        List<TankFoodBatch> batches)
    {
        float chamberNutrition = 0f;
        float chamberMinRotDays = float.PositiveInfinity;

        for (int i = 0; i < chamber.Count; i++)
        {
            Thing thing = chamber[i];
            if (thing == null || thing.Destroyed || thing.stackCount <= 0 || thing.def.ingestible == null)
            {
                continue;
            }

            bool isHemogen = string.Equals(thing.def.defName, "HemogenPack", StringComparison.Ordinal);
            bool isNeverForNutrition = thing.def.ingestible.preferability == FoodPreferability.NeverForNutrition;
            float unitNut = thing.def.ingestible.CachedNutrition;
            bool willEat = FoodUtility.WillEat(pawn, thing, pawn, careIfNotAcceptableForTitle: false);

            if (!TankAttachmentLogic.IsEligibleForAutoFeedFood(
                    thing.IngestibleNow,
                    thing.def.IsDrug,
                    isNeverForNutrition,
                    isHemogen,
                    unitNut,
                    willEat))
            {
                continue;
            }

            chamberNutrition += unitNut * thing.stackCount;

            if (!tankHasRefrigeration)
            {
                CompRottable? rot = thing.TryGetComp<CompRottable>();
                if (rot != null)
                {
                    float days = ComputeRotDaysAtTile(rot, tile);
                    if (days < chamberMinRotDays)
                    {
                        chamberMinRotDays = days;
                    }
                }
            }
        }

        if (chamberNutrition > 0f)
        {
            batches.Add(new TankFoodBatch(chamberNutrition, tankHasRefrigeration ? float.PositiveInfinity : chamberMinRotDays));
        }
    }

    private static float ComputeMinRotDaysFromTransferable(TransferableOneWay transferable, bool isRottable, PlanetTile tile)
    {
        if (!isRottable)
        {
            return float.PositiveInfinity;
        }

        float minDays = float.PositiveInfinity;
        int counted = 0;
        for (int i = 0; i < transferable.things.Count && counted < transferable.CountToTransfer; i++)
        {
            Thing thing = transferable.things[i];
            if (thing == null || thing.Destroyed)
            {
                continue;
            }

            counted += thing.stackCount;
            CompRottable? rot = thing.TryGetComp<CompRottable>();
            if (rot != null)
            {
                float days = ComputeRotDaysAtTile(rot, tile);
                if (days < minDays)
                {
                    minDays = days;
                }
            }
        }

        return minDays;
    }

    private static float ComputeRotDaysAtTile(CompRottable rot, PlanetTile tile)
    {
        if (rot.Stage != RotStage.Fresh)
        {
            return 0f;
        }

        if (tile.Valid)
        {
            int approxTicks = DaysUntilRotCalculator.ApproxTicksUntilRot_AssumeTimePassesBy(rot, tile, null);
            return approxTicks >= 72000000
                ? float.PositiveInfinity
                : MathF.Max(0f, approxTicks / (float)GenDate.TicksPerDay);
        }

        int currentTicks = rot.TicksUntilRotAtCurrentTemp;
        return currentTicks >= 72000000
            ? float.PositiveInfinity
            : MathF.Max(0f, currentTicks / (float)GenDate.TicksPerDay);
    }

    private static bool AnyPawnWillEat(List<Pawn> pawns, Thing? item)
    {
        if (item == null || item.Destroyed || pawns == null || pawns.Count == 0)
        {
            return false;
        }

        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn p = pawns[i];
            if (p != null && !p.Dead && FoodUtility.WillEat(p, item, p, careIfNotAcceptableForTitle: false))
            {
                return true;
            }
        }

        return false;
    }

    private static Func<TInstance, TResult>? CreateFieldGetter<TInstance, TResult>(string fieldName)
    {
        try
        {
            FieldInfo? field = typeof(TInstance).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            if (field == null || field.FieldType != typeof(TResult))
            {
                return null;
            }

            ParameterExpression param = Expression.Parameter(typeof(TInstance), "inst");
            MemberExpression access = Expression.Field(param, field);
            return Expression.Lambda<Func<TInstance, TResult>>(access, param).Compile();
        }
        catch (Exception ex)
        {
            HumanTankerLog.Warning($"Failed to bind {typeof(TInstance).Name}.{fieldName} getter: {ex.Message}");
            return null;
        }
    }
}

/// <summary>
/// Excludes Royalty/quest shuttles and drop pods (Dialog_LoadTransporters) from caravan tank mass discounts.
/// </summary>
[HarmonyPatch]
public static class Patch_Dialog_LoadTransporters_ExcludeScope
{
    [HarmonyTargetMethods]
    public static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? doWin = AccessTools.Method(typeof(Dialog_LoadTransporters), nameof(Dialog_LoadTransporters.DoWindowContents), [typeof(Rect)]);
        if (doWin != null) yield return doWin;

        MethodInfo? getMass = AccessTools.PropertyGetter(typeof(Dialog_LoadTransporters), "MassUsage");
        if (getMass != null) yield return getMass;
    }

    [HarmonyPrefix]
    public static void Prefix() => CaravanProjectionContext.EnterTransporterDialog();

    [HarmonyFinalizer]
    public static void Finalizer() => CaravanProjectionContext.ExitTransporterDialog();
}

/// <summary>
/// Narrowly scopes Dialog_FormCaravan projections around its dirty-cached getters (0 allocations on idle IMGUI frames,
/// always fresh across Notify_TransferablesChanged and SelectApproximateBestTravelSupplies).
/// </summary>
[HarmonyPatch]
public static class Patch_Dialog_FormCaravan_ProjectionGetters
{
    [HarmonyTargetMethods]
    public static IEnumerable<MethodBase> TargetMethods()
    {
        string[] propNames = ["MassUsage", "MassCapacity", "DaysWorthOfFood", "TilesPerDay", "TicksToArrive"];
        for (int i = 0; i < propNames.Length; i++)
        {
            MethodInfo? getter = AccessTools.PropertyGetter(typeof(Dialog_FormCaravan), propNames[i]);
            if (getter != null)
            {
                yield return getter;
            }
        }
    }

    [HarmonyPrefix]
    public static void Prefix(Dialog_FormCaravan __instance, MethodBase __originalMethod, out (bool Pushed, CaravanProjectionResult? Previous) __state)
    {
        if (CaravanProjectionContext.Current != null || !CaravanProjectionContext.IsDialogGetterDirty(__instance, __originalMethod?.Name))
        {
            __state = (false, null);
            return;
        }

        PlanetTile tile = CaravanProjectionContext.GetTileForDialog(__instance);
        CaravanProjectionResult? proj = CaravanProjectionContext.BuildFromTransferables(__instance?.transferables, tile);
        __state = (true, CaravanProjectionContext.Push(proj));
    }

    [HarmonyFinalizer]
    public static void Finalizer((bool Pushed, CaravanProjectionResult? Previous) __state)
    {
        if (__state.Pushed)
        {
            CaravanProjectionContext.Pop(__state.Previous);
        }
    }
}

[HarmonyPatch(typeof(Dialog_FormCaravan), "SelectApproximateBestTravelSupplies")]
public static class Patch_Dialog_FormCaravan_SelectSuppliesScope
{
    public static void Prefix(Dialog_FormCaravan __instance, out Dialog_FormCaravan? __state)
    {
        __state = CaravanProjectionContext.PushSupplySelectionDialog(__instance);
    }

    public static void Finalizer(Dialog_FormCaravan? __state)
    {
        CaravanProjectionContext.PopSupplySelectionDialog(__state);
    }
}

[HarmonyPatch(typeof(MassUtility), nameof(MassUtility.Capacity), typeof(Pawn), typeof(StringBuilder))]
public static class Patch_MassUtility_Capacity_TankFill
{
    public static void Postfix(Pawn p, StringBuilder? explanation, ref float __result, bool __runOriginal)
    {
        if (!__runOriginal || CaravanProjectionContext.IsInTransporterDialog || __result <= 0f || p == null)
        {
            return;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(p);
        if (tank == null)
        {
            return;
        }

        float fillFrac = CaravanProjectionContext.TryGetProjectedFill(p.thingIDNumber, out float projected)
            ? projected
            : tank.FillFraction;

        float factor = TankMath.ComputeCarryCapacityFactor(HumanTankerMod.Settings, fillFrac);
        if (MathF.Abs(factor - 1f) <= 0.001f)
        {
            return;
        }

        float before = __result;
        __result = MathF.Max(0f, __result * factor);
        if (explanation != null)
        {
            float delta = __result - before;
            explanation.Append($"\n  - Human tank fill ({fillFrac * 100f:F0}%): {delta.ToStringMassOffset()}");
        }
    }
}

[HarmonyPatch(typeof(CollectionsMassCalculator), nameof(CollectionsMassCalculator.CapacityTransferables), typeof(List<TransferableOneWay>), typeof(StringBuilder))]
public static class Patch_CollectionsMassCalculator_CapacityTransferables
{
    public static void Prefix(List<TransferableOneWay> transferables, out (bool Pushed, CaravanProjectionResult? Previous) __state)
    {
        if (CaravanProjectionContext.IsInTransporterDialog || CaravanProjectionContext.Current != null)
        {
            __state = (false, null);
            return;
        }

        CaravanProjectionResult? proj = CaravanProjectionContext.BuildFromTransferables(transferables, PlanetTile.Invalid);
        __state = (true, CaravanProjectionContext.Push(proj));
    }

    public static void Finalizer((bool Pushed, CaravanProjectionResult? Previous) __state)
    {
        if (__state.Pushed)
        {
            CaravanProjectionContext.Pop(__state.Previous);
        }
    }
}

[HarmonyPatch(typeof(CollectionsMassCalculator), nameof(CollectionsMassCalculator.MassUsageTransferables), typeof(List<TransferableOneWay>), typeof(IgnorePawnsInventoryMode), typeof(bool), typeof(bool))]
public static class Patch_CollectionsMassCalculator_MassUsageTransferables
{
    public static void Postfix(List<TransferableOneWay> transferables, bool includePawnsMass, ref float __result, bool __runOriginal)
    {
        if (!__runOriginal || CaravanProjectionContext.IsInTransporterDialog || includePawnsMass || __result <= 0f || transferables == null || transferables.Count == 0)
        {
            return;
        }

        CaravanProjectionResult? proj = CaravanProjectionContext.Current ?? CaravanProjectionContext.BuildFromTransferables(transferables, PlanetTile.Invalid);
        if (proj == null || MathF.Abs(proj.MassSavingsKg) <= 0.001f)
        {
            return;
        }

        __result = MathF.Max(0f, __result - proj.MassSavingsKg);
    }
}

[HarmonyPatch(typeof(CaravanTicksPerMoveUtility), nameof(CaravanTicksPerMoveUtility.GetTicksPerMove), typeof(List<Pawn>), typeof(float), typeof(float), typeof(bool), typeof(StringBuilder))]
public static class Patch_CaravanTicksPerMoveUtility_TankMobility
{
    public static void Postfix(List<Pawn>? pawns, bool isShuttle, StringBuilder? explanation, ref int __result, bool __runOriginal)
    {
        if (!__runOriginal || isShuttle || pawns == null || pawns.Count == 0 || __result <= 0)
        {
            return;
        }

        CaravanProjectionResult? supplyProj = null;
        if (CaravanProjectionContext.Current == null && CaravanProjectionContext.ActiveSupplySelectionDialog != null)
        {
            Dialog_FormCaravan dlg = CaravanProjectionContext.ActiveSupplySelectionDialog;
            supplyProj = CaravanProjectionContext.BuildFromTransferables(dlg.transferables, CaravanProjectionContext.GetTileForDialog(dlg));
        }

        int activeHumanlikes = 0;
        List<float>? activeTankerFills = null;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (pawn == null || pawn.Dead || pawn.Downed || pawn.RaceProps?.Humanlike != true)
            {
                continue;
            }

            activeHumanlikes++;
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (tank == null)
            {
                continue;
            }

            activeTankerFills ??= new List<float>(4);
            float fillFrac;
            if (CaravanProjectionContext.TryGetProjectedFill(pawn.thingIDNumber, out float projected))
            {
                fillFrac = projected;
            }
            else if (supplyProj != null && supplyProj.ProjectedFillFractionByPawnId.TryGetValue(pawn.thingIDNumber, out float supplyProjected))
            {
                fillFrac = supplyProjected;
            }
            else
            {
                fillFrac = tank.FillFraction;
            }

            activeTankerFills.Add(fillFrac);
        }

        if (activeHumanlikes <= 0 || activeTankerFills == null || activeTankerFills.Count == 0)
        {
            return;
        }

        float speedFactor = CaravanProjectionModel.ComputeCaravanSpeedFactor(
            activeHumanlikes,
            activeTankerFills,
            HumanTankerMod.Settings);

        if (MathF.Abs(speedFactor - 1f) <= 0.005f)
        {
            return;
        }

        __result = Math.Max(1, Mathf.RoundToInt(__result / speedFactor));
        if (explanation != null)
        {
            float adjustedTilesPerDay = GenDate.TicksPerDay / (float)__result;
            explanation.AppendLine();
            explanation.Append($"  - Human tanker mobility: x{speedFactor:F2}");
            explanation.AppendLine();
            explanation.Append($"Adjusted speed with tankers: {adjustedTilesPerDay:0.#} tiles/day");
        }
    }
}

[HarmonyPatch(typeof(DaysWorthOfFoodCalculator), nameof(DaysWorthOfFoodCalculator.ApproxDaysWorthOfFood), typeof(List<TransferableOneWay>), typeof(PlanetTile), typeof(IgnorePawnsInventoryMode), typeof(Faction), typeof(WorldPath), typeof(float), typeof(int))]
public static class Patch_DaysWorthOfFood_Transferables
{
    public static void Postfix(List<TransferableOneWay>? transferables, PlanetTile tile, ref float __result, bool __runOriginal)
    {
        if (!__runOriginal || CaravanProjectionContext.IsInTransporterDialog || transferables == null || transferables.Count == 0)
        {
            return;
        }

        CaravanProjectionResult? proj = CaravanProjectionContext.Current ?? CaravanProjectionContext.BuildFromTransferables(transferables, tile);
        if (proj == null || proj.TankerNutritionStates.Count == 0)
        {
            return;
        }

        int ticksAbs = Find.TickManager?.TicksAbs ?? 0;
        List<Pawn> selectedPawns = new();
        bool hasLactatingFeeder = false;

        for (int i = 0; i < transferables.Count; i++)
        {
            TransferableOneWay? t = transferables[i];
            if (t == null || t.CountToTransfer <= 0 || !t.HasAnyThing || t.AnyThing is not Pawn)
            {
                continue;
            }

            int count = Math.Min(t.CountToTransfer, t.things.Count);
            for (int p = 0; p < count; p++)
            {
                if (t.things[p] is Pawn pawn)
                {
                    selectedPawns.Add(pawn);
                    if (!hasLactatingFeeder && CaravanProjectionContext.IsLactatingFeeder(pawn))
                    {
                        hasLactatingFeeder = true;
                    }
                }
            }
        }

        float totalSharedDaily = 0f;
        float nonTankerSharedDaily = 0f;
        for (int i = 0; i < selectedPawns.Count; i++)
        {
            Pawn pawn = selectedPawns[i];
            if (!CaravanProjectionContext.NeedsSharedCaravanFood(pawn, tile, ticksAbs, hasLactatingFeeder))
            {
                continue;
            }

            float daily = CaravanProjectionContext.ComputeBaseDailyNutritionNeed(pawn);
            if (daily <= 0f)
            {
                continue;
            }

            totalSharedDaily += daily;
            if (!TankUtility.HasTank(pawn))
            {
                nonTankerSharedDaily += daily;
            }
        }

        __result = CaravanProjectionModel.ComputeAdjustedDaysWorthOfFood(
            __result,
            totalSharedDaily,
            nonTankerSharedDaily,
            proj.TankerNutritionStates,
            proj.ProjectedFoodRemovedFromSharedNutrition,
            HumanTankerMod.Settings);
    }
}

[HarmonyPatch(typeof(DaysWorthOfFoodCalculator), nameof(DaysWorthOfFoodCalculator.ApproxDaysWorthOfFood), typeof(Caravan))]
public static class Patch_DaysWorthOfFood_Caravan
{
    public static void Postfix(Caravan? caravan, ref float __result, bool __runOriginal)
    {
        if (!__runOriginal || caravan == null)
        {
            return;
        }

        List<Pawn> pawns = caravan.PawnsListForReading;
        if (pawns == null || pawns.Count == 0)
        {
            return;
        }

        int ticksAbs = Find.TickManager?.TicksAbs ?? 0;
        PlanetTile tile = caravan.Tile;
        bool hasLactatingFeeder = false;
        for (int i = 0; i < pawns.Count; i++)
        {
            if (CaravanProjectionContext.IsLactatingFeeder(pawns[i]))
            {
                hasLactatingFeeder = true;
                break;
            }
        }

        List<CaravanTankerSnapshot>? tankers = null;
        float totalSharedDaily = 0f;
        float nonTankerSharedDaily = 0f;

        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (pawn == null || pawn.Dead)
            {
                continue;
            }

            bool needsSharedFood = CaravanProjectionContext.NeedsSharedCaravanFood(pawn, tile, ticksAbs, hasLactatingFeeder);
            float daily = needsSharedFood ? CaravanProjectionContext.ComputeBaseDailyNutritionNeed(pawn) : 0f;
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);

            if (tank != null)
            {
                tankers ??= new List<CaravanTankerSnapshot>(4);
                tankers.Add(CaravanProjectionContext.BuildSnapshot(pawn, tank, tile, needsSharedFood, daily));
            }

            if (daily > 0f)
            {
                totalSharedDaily += daily;
                if (tank == null)
                {
                    nonTankerSharedDaily += daily;
                }
            }
        }

        if (tankers == null || tankers.Count == 0)
        {
            return;
        }

        CaravanProjectionResult proj = CaravanProjectionModel.Simulate(
            tankers,
            Array.Empty<CaravanLiquidTransferItem>(),
            HumanTankerMod.Settings);

        __result = CaravanProjectionModel.ComputeAdjustedDaysWorthOfFood(
            __result,
            totalSharedDaily,
            nonTankerSharedDaily,
            proj.TankerNutritionStates,
            projectedFoodRemovedFromSharedNutrition: 0f,
            HumanTankerMod.Settings);
    }
}

/// <summary>
/// Prefers reachable compatible tanker caravanners as carrier when gathering routable caravan liquids,
/// before falling back to pack animals.
/// </summary>
[HarmonyPatch(typeof(JobDriver_PrepareCaravan_GatherItems), "FindBestCarrier", typeof(bool))]
public static class Patch_PrepareCaravan_FindBestCarrier_PreferTanker
{
    public static void Postfix(JobDriver_PrepareCaravan_GatherItems __instance, bool onlyAnimals, ref Pawn? __result, bool __runOriginal)
    {
        if (!__runOriginal || !onlyAnimals || __instance?.pawn == null)
        {
            return;
        }

        Thing? carried = __instance.pawn.carryTracker?.CarriedThing;
        List<Thing>? unpackedItems = carried == null
            ? CaravanProjectionContext.TryGetUnpackedCaravanItems(__instance.pawn.inventory)
            : null;

        if (carried != null)
        {
            if (!LiquidCatalog.IsStorableLiquid(carried.def))
            {
                return;
            }
        }
        else
        {
            // In HaulInInventory mode, only redirect to a tanker carrier when all unpacked items to offload
            // are storable liquids (otherwise let vanilla offload mixed non-liquids like Steel/Bedrolls to pack animals).
            if (unpackedItems == null || unpackedItems.Count == 0)
            {
                return;
            }

            for (int u = 0; u < unpackedItems.Count; u++)
            {
                Thing unpacked = unpackedItems[u];
                if (unpacked == null || unpacked.Destroyed || !LiquidCatalog.IsStorableLiquid(unpacked.def))
                {
                    return;
                }
            }
        }

        Lord? lord = __instance.job?.lord ?? __instance.pawn.GetLord();
        List<Pawn>? ownedPawns = lord?.ownedPawns;
        if (ownedPawns == null || ownedPawns.Count == 0)
        {
            return;
        }

        bool allowFoodSiphon = !CaravanProjectionContext.HasNonAutoFeedEatersInLord(lord);
        Pawn? bestTanker = null;
        float bestDistSq = float.MaxValue;
        IntVec3 origin = __instance.pawn.Position;

        for (int i = 0; i < ownedPawns.Count; i++)
        {
            Pawn candidate = ownedPawns[i];
            if (candidate == null || candidate.Dead || candidate.Downed || candidate.IsBurning() || MassUtility.IsOverEncumbered(candidate))
            {
                continue;
            }

            // Never self-select in HaulInInventory mode (would clear cache and strand items on the gatherer)
            if (carried == null && candidate == __instance.pawn)
            {
                continue;
            }

            Hediff_HumanTank? tank = TankUtility.TryGetTank(candidate);
            if (tank == null)
            {
                continue;
            }

            bool tankerAcceptsAll = true;
            if (carried != null)
            {
                tankerAcceptsAll = CaravanProjectionContext.CanRouteCaravanItemIntoTank(candidate, tank, carried, allowFoodSiphon);
            }
            else if (unpackedItems != null)
            {
                for (int u = 0; u < unpackedItems.Count; u++)
                {
                    if (!CaravanProjectionContext.CanRouteCaravanItemIntoTank(candidate, tank, unpackedItems[u], allowFoodSiphon))
                    {
                        tankerAcceptsAll = false;
                        break;
                    }
                }
            }

            if (!tankerAcceptsAll)
            {
                continue;
            }

            if (!JobDriver_PrepareCaravan_GatherItems.IsUsableCarrier(candidate, __instance.pawn, allowColonists: true))
            {
                continue;
            }

            float distSq = (candidate.Position - origin).LengthHorizontalSquared;
            if (distSq < bestDistSq && __instance.pawn.CanReach(candidate, PathEndMode.Touch, Danger.Some))
            {
                bestDistSq = distSq;
                bestTanker = candidate;
            }
        }

        if (bestTanker != null)
        {
            __result = bestTanker;
        }
    }
}

/// <summary>
/// Routes newly packed compatible liquids straight into the carrier's / gatherer's tank immediately
/// when transfer toils finish (before JumpToToil loops and before inventory encumbrance checks).
/// </summary>
[HarmonyPatch]
public static class Patch_PrepareCaravan_GatherItems_ImmediateTankRoute
{
    [HarmonyTargetMethods]
    public static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? place = AccessTools.Method(typeof(JobDriver_PrepareCaravan_GatherItems), "PlaceTargetInCarrierInventory");
        if (place != null) yield return place;

        MethodInfo? addHauled = AccessTools.Method(typeof(JobDriver_PrepareCaravan_GatherItems), "AddHauledItemsToCarrier", [typeof(Toil)]);
        if (addHauled != null) yield return addHauled;

        MethodInfo? haulInv = AccessTools.Method(typeof(JobDriver_PrepareCaravan_GatherItems), "HaulCaravanItemInInventory", [typeof(Toil)]);
        if (haulInv != null) yield return haulInv;
    }

    [HarmonyPostfix]
    public static void Postfix(JobDriver_PrepareCaravan_GatherItems __instance, Toil? __result, bool __runOriginal)
    {
        if (!__runOriginal || __result == null || __instance == null)
        {
            return;
        }

        __result.AddFinishAction(() =>
        {
            Lord? lord = __instance.job?.lord ?? __instance.pawn?.GetLord();
            bool allowFoodSiphon = !CaravanProjectionContext.HasNonAutoFeedEatersInLord(lord);
            if (__instance.Carrier != null)
            {
                CaravanProjectionContext.RouteOwnInventoryLiquidsIntoTank(__instance.Carrier, allowFoodSiphon);
            }

            if (__instance.pawn != null
                && __instance.pawn != __instance.Carrier
                && lord != null
                && __instance.pawn.GetLord() == lord)
            {
                CaravanProjectionContext.RouteOwnInventoryLiquidsIntoTank(__instance.pawn, allowFoodSiphon);
            }
        });
    }
}

[HarmonyPatch]
public static class Patch_CaravanExitMapUtility_ExitJoinScope
{
    [HarmonyTargetMethods]
    public static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? exitJoin = AccessTools.Method(typeof(CaravanExitMapUtility), nameof(CaravanExitMapUtility.ExitMapAndJoinOrCreateCaravan));
        if (exitJoin != null)
        {
            yield return exitJoin;
        }
    }

    [HarmonyPrefix]
    public static void Prefix() => CaravanProjectionContext.EnterExitMapJoin();

    [HarmonyFinalizer]
    public static void Finalizer() => CaravanProjectionContext.ExitExitMapJoin();
}

[HarmonyPatch(typeof(CaravanMaker), nameof(CaravanMaker.MakeCaravan), typeof(IEnumerable<Pawn>), typeof(Faction), typeof(PlanetTile), typeof(bool))]
public static class Patch_CaravanMaker_MakeCaravan_FillTanks
{
    public static void Prefix()
    {
        CaravanProjectionContext.EnterMakeCaravan();
    }

    public static void Finalizer()
    {
        CaravanProjectionContext.ExitMakeCaravan();
    }

    public static void Postfix(Caravan? __result, bool __runOriginal)
    {
        if (!__runOriginal || __result == null)
        {
            return;
        }

        bool allowFoodSiphon = !__result.autoJoinable && !CaravanProjectionContext.IsInExitMapJoin;
        if (CaravanProjectionContext.RouteCaravanLiquidsIntoTanks(__result, allowFoodSiphon))
        {
            __result.RecacheInventory();
        }
    }
}

[HarmonyPatch(typeof(Caravan), nameof(Caravan.AddPawn), typeof(Pawn), typeof(bool))]
public static class Patch_Caravan_AddPawn_FillTanks
{
    public static void Postfix(Caravan __instance, bool __runOriginal)
    {
        if (!__runOriginal || __instance == null || CaravanProjectionContext.IsInMakeCaravan)
        {
            return;
        }

        // During staggered map exits (autoJoinable / ExitMapAndJoinOrCreateCaravan), defer food siphoning
        // so an early-exiting Auto-Feed tanker does not siphon companions' food before remaining pawns exit.
        bool allowFoodSiphon = !__instance.autoJoinable && !CaravanProjectionContext.IsInExitMapJoin;
        if (CaravanProjectionContext.RouteCaravanLiquidsIntoTanks(__instance, allowFoodSiphon))
        {
            __instance.RecacheInventory();
        }
    }
}

[HarmonyPatch(typeof(Caravan), nameof(Caravan.Notify_Merged), typeof(List<Caravan>))]
public static class Patch_Caravan_NotifyMerged_FillTanks
{
    public static void Postfix(Caravan __instance, bool __runOriginal)
    {
        if (!__runOriginal || __instance == null)
        {
            return;
        }

        if (CaravanProjectionContext.RouteCaravanLiquidsIntoTanks(__instance, allowFoodSiphon: !__instance.autoJoinable))
        {
            __instance.RecacheInventory();
        }
    }
}
