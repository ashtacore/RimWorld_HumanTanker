using System;
using System.Collections.Generic;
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

namespace HumanTanker.Patches;

/// <summary>
/// Scoped projection helper for Dialog_FormCaravan and formed Caravans (Issue #14).
/// Maps TransferableOneWay lists and Caravan pawn lists into CaravanProjectionModel snapshots.
/// </summary>
internal static class CaravanProjectionContext
{
    [ThreadStatic]
    private static CaravanProjectionResult? _activeProjection;

    public static CaravanProjectionResult? Current => _activeProjection;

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

    public static CaravanProjectionResult? BuildFromTransferables(List<TransferableOneWay>? transferables)
    {
        if (transferables == null || transferables.Count == 0)
        {
            return null;
        }

        List<CaravanTankerSnapshot> tankers = new();
        List<CaravanLiquidTransferItem> liquids = new();
        Dictionary<string, Thing> sampleByDefName = new(StringComparer.Ordinal);

        for (int i = 0; i < transferables.Count; i++)
        {
            TransferableOneWay? t = transferables[i];
            if (t == null || t.CountToTransfer <= 0 || !t.HasAnyThing)
            {
                continue;
            }

            if (t.AnyThing is not Pawn)
            {
                ThingDef? def = t.ThingDef;
                if (def == null || !LiquidCatalog.IsStorableLiquid(def))
                {
                    continue;
                }

                sampleByDefName[def.defName] = t.AnyThing;
                float unitNutrition = def.IsNutritionGivingIngestible ? def.ingestible.CachedNutrition : 0f;
                bool isNutritiousAutoFeed = def.IsNutritionGivingIngestible
                    && !def.IsDrug
                    && def.ingestible.preferability != FoodPreferability.NeverForNutrition
                    && !string.Equals(def.defName, "HemogenPack", StringComparison.Ordinal)
                    && unitNutrition > 0f;

                bool isRottable = def.HasComp(typeof(CompRottable));
                float daysUntilRot = ComputeMinRotDaysFromTransferable(t, isRottable);

                liquids.Add(new CaravanLiquidTransferItem(
                    DefName: def.defName,
                    UnitMass: def.BaseMass,
                    UnitNutrition: unitNutrition,
                    Count: t.CountToTransfer,
                    IsNutritiousForAutoFeed: isNutritiousAutoFeed,
                    IsRottable: isRottable,
                    DaysUntilRot: daysUntilRot));
            }
        }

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
                    Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
                    if (tank != null)
                    {
                        tankers.Add(BuildSnapshot(pawn, tank, sampleByDefName));
                    }
                }
            }
        }

        if (tankers.Count == 0)
        {
            return null;
        }

        return CaravanProjectionModel.Simulate(tankers, liquids, HumanTankerMod.Settings);
    }

    public static CaravanTankerSnapshot BuildSnapshot(
        Pawn pawn,
        Hediff_HumanTank tank,
        Dictionary<string, Thing>? sampleByDefName = null)
    {
        float baseDailyNeed = ComputeBaseDailyNutritionNeed(pawn);
        bool eatsFood = pawn.RaceProps?.EatsFood == true && pawn.needs?.food != null && !pawn.Deathresting;

        float existingNut = 0f;
        float minRotDays = float.PositiveInfinity;
        if (tank.HasAutoFeed && eatsFood)
        {
            AccumulateTankNutritiousFood(pawn, tank.ChamberA, tank.HasRefrigeration, ref existingNut, ref minRotDays);
            if (tank.IsDualTank)
            {
                AccumulateTankNutritiousFood(pawn, tank.ChamberB, tank.HasRefrigeration, ref existingNut, ref minRotDays);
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
            EatsFood = eatsFood,
            BaseDailyNutritionNeed = baseDailyNeed,
            ChamberALiquidDef = tank.ChamberALiquidDef?.defName,
            ChamberALiters = tank.StoredLitersA,
            ChamberBLiquidDef = tank.ChamberBLiquidDef?.defName,
            ChamberBLiters = tank.StoredLitersB,
            ExistingNutritiousNutrition = existingNut,
            ExistingNutritiousMinRotDays = minRotDays,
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

    public static float ComputeBaseDailyNutritionNeed(Pawn pawn)
    {
        Need_Food? food = pawn.needs?.food;
        if (food == null || pawn.RaceProps?.EatsFood != true)
        {
            return 0f;
        }

        float fallPerTick = food.FoodFallPerTickAssumingCategory(HungerCategory.Fed);
        return float.IsFinite(fallPerTick) && fallPerTick > 0f
            ? fallPerTick * GenDate.TicksPerDay
            : 0f;
    }

    private static void AccumulateTankNutritiousFood(
        Pawn pawn,
        ThingOwner<Thing> chamber,
        bool tankHasRefrigeration,
        ref float totalNutrition,
        ref float minRotDays)
    {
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

            totalNutrition += unitNut * thing.stackCount;

            if (!tankHasRefrigeration)
            {
                CompRottable? rot = thing.TryGetComp<CompRottable>();
                if (rot != null)
                {
                    float days = rot.Stage == RotStage.Fresh
                        ? MathF.Max(0f, rot.TicksUntilRotAtCurrentTemp / (float)GenDate.TicksPerDay)
                        : 0f;
                    if (days < minRotDays)
                    {
                        minRotDays = days;
                    }
                }
            }
        }
    }

    private static float ComputeMinRotDaysFromTransferable(TransferableOneWay transferable, bool isRottable)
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
                float days = rot.Stage == RotStage.Fresh
                    ? MathF.Max(0f, rot.TicksUntilRotAtCurrentTemp / (float)GenDate.TicksPerDay)
                    : 0f;
                if (days < minDays)
                {
                    minDays = days;
                }
            }
        }

        return minDays;
    }

    /// <summary>
    /// Moves compatible liquid stacks from a single pawn's backpack inventory into their own tank
    /// up to their configured capacity limit and liquid filter.
    /// </summary>
    public static void RouteOwnInventoryLiquidsIntoTank(Pawn? pawn)
    {
        if (pawn?.inventory?.innerContainer == null)
        {
            return;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null || tank.RemainingEffectiveCapacityLiters < TankMath.MinUnitLiters)
        {
            return;
        }

        ThingOwner<Thing> inv = pawn.inventory.innerContainer;
        for (int i = inv.Count - 1; i >= 0; i--)
        {
            Thing item = inv[i];
            if (item == null || item.Destroyed || item.stackCount <= 0 || !LiquidCatalog.IsStorableLiquid(item.def))
            {
                continue;
            }

            if (tank.EstimateCanAddCount(item.def, item.stackCount) > 0)
            {
                tank.TryAddLiquid(item);
            }
        }
    }

    /// <summary>
    /// On caravan departure, tops up every compatible caravanner's tank from caravan inventories
    /// (pack animals & colonists) up to each tanker's configured capacity limit and filter.
    /// </summary>
    public static void RouteCaravanLiquidsIntoTanks(Caravan? caravan)
    {
        if (caravan == null)
        {
            return;
        }

        List<Pawn> pawns = caravan.PawnsListForReading;
        if (pawns == null || pawns.Count == 0)
        {
            return;
        }

        List<(Pawn Pawn, Hediff_HumanTank Tank)> tankers = new();
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn p = pawns[i];
            Hediff_HumanTank? tank = TankUtility.TryGetTank(p);
            if (tank != null)
            {
                RouteOwnInventoryLiquidsIntoTank(p);
                if (tank.RemainingEffectiveCapacityLiters >= TankMath.MinUnitLiters)
                {
                    tankers.Add((p, tank));
                }
            }
        }

        if (tankers.Count == 0)
        {
            return;
        }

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

                for (int tIdx = 0; tIdx < tankers.Count && !item.Destroyed && item.stackCount > 0; tIdx++)
                {
                    Hediff_HumanTank tank = tankers[tIdx].Tank;
                    if (tank.EstimateCanAddCount(item.def, item.stackCount) > 0)
                    {
                        tank.TryAddLiquid(item);
                    }
                }
            }
        }
    }
}

[HarmonyPatch(typeof(Dialog_FormCaravan), nameof(Dialog_FormCaravan.DoWindowContents), typeof(Rect))]
public static class Patch_Dialog_FormCaravan_ProjectionScope
{
    public static void Prefix(Dialog_FormCaravan __instance, out CaravanProjectionResult? __state)
    {
        CaravanProjectionResult? proj = CaravanProjectionContext.BuildFromTransferables(__instance?.transferables);
        __state = CaravanProjectionContext.Push(proj);
    }

    public static void Finalizer(CaravanProjectionResult? __state)
    {
        CaravanProjectionContext.Pop(__state);
    }
}

[HarmonyPatch(typeof(MassUtility), nameof(MassUtility.Capacity), typeof(Pawn), typeof(StringBuilder))]
public static class Patch_MassUtility_Capacity_TankFill
{
    public static void Postfix(Pawn p, StringBuilder? explanation, ref float __result, bool __runOriginal)
    {
        if (!__runOriginal || __result <= 0f || p == null)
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
            explanation.AppendLine($"  - Human tank fill ({fillFrac * 100f:F0}%): {delta.ToStringMassOffset()}");
        }
    }
}

[HarmonyPatch(typeof(CollectionsMassCalculator), nameof(CollectionsMassCalculator.CapacityTransferables), typeof(List<TransferableOneWay>), typeof(StringBuilder))]
public static class Patch_CollectionsMassCalculator_CapacityTransferables
{
    public static void Prefix(List<TransferableOneWay> transferables, out (bool Pushed, CaravanProjectionResult? Previous) __state)
    {
        if (CaravanProjectionContext.Current != null)
        {
            __state = (false, null);
            return;
        }

        CaravanProjectionResult? proj = CaravanProjectionContext.BuildFromTransferables(transferables);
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
        if (!__runOriginal || includePawnsMass || __result <= 0f || transferables == null || transferables.Count == 0)
        {
            return;
        }

        CaravanProjectionResult? proj = CaravanProjectionContext.Current ?? CaravanProjectionContext.BuildFromTransferables(transferables);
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

        List<float>? tankerFills = null;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (tank == null)
            {
                continue;
            }

            tankerFills ??= new List<float>(4);
            float fillFrac = CaravanProjectionContext.TryGetProjectedFill(pawn.thingIDNumber, out float projected)
                ? projected
                : tank.FillFraction;
            tankerFills.Add(fillFrac);
        }

        if (tankerFills == null || tankerFills.Count == 0)
        {
            return;
        }

        float speedFactor = CaravanProjectionModel.ComputeCaravanSpeedFactor(
            pawns.Count,
            tankerFills,
            HumanTankerMod.Settings);

        if (MathF.Abs(speedFactor - 1f) <= 0.005f)
        {
            return;
        }

        __result = Math.Max(1, Mathf.RoundToInt(__result / speedFactor));
        if (explanation != null)
        {
            explanation.AppendLine();
            explanation.Append($"  - Human tanker mobility: x{speedFactor:F2}");
        }
    }
}

[HarmonyPatch(typeof(DaysWorthOfFoodCalculator), nameof(DaysWorthOfFoodCalculator.ApproxDaysWorthOfFood), typeof(List<TransferableOneWay>), typeof(PlanetTile), typeof(IgnorePawnsInventoryMode), typeof(Faction), typeof(WorldPath), typeof(float), typeof(int))]
public static class Patch_DaysWorthOfFood_Transferables
{
    public static void Postfix(List<TransferableOneWay>? transferables, ref float __result, bool __runOriginal)
    {
        if (!__runOriginal || transferables == null || transferables.Count == 0)
        {
            return;
        }

        CaravanProjectionResult? proj = CaravanProjectionContext.Current ?? CaravanProjectionContext.BuildFromTransferables(transferables);
        if (proj == null || proj.TankerNutritionStates.Count == 0)
        {
            return;
        }

        float totalBaseDaily = 0f;
        float nonTankerDaily = 0f;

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
                if (t.things[p] is not Pawn pawn || pawn.Deathresting)
                {
                    continue;
                }

                float daily = CaravanProjectionContext.ComputeBaseDailyNutritionNeed(pawn);
                if (daily <= 0f)
                {
                    continue;
                }

                totalBaseDaily += daily;
                if (!TankUtility.HasTank(pawn))
                {
                    nonTankerDaily += daily;
                }
            }
        }

        __result = CaravanProjectionModel.ComputeAdjustedDaysWorthOfFood(
            __result,
            totalBaseDaily,
            nonTankerDaily,
            proj.TankerNutritionStates,
            proj.ProjectedIntoAutoFeedTanksNutrition,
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

        List<CaravanTankerSnapshot>? tankers = null;
        float totalBaseDaily = 0f;
        float nonTankerDaily = 0f;

        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (pawn == null || pawn.Dead)
            {
                continue;
            }

            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            if (tank != null)
            {
                tankers ??= new List<CaravanTankerSnapshot>(4);
                tankers.Add(CaravanProjectionContext.BuildSnapshot(pawn, tank));
            }

            if (!pawn.Deathresting)
            {
                float daily = CaravanProjectionContext.ComputeBaseDailyNutritionNeed(pawn);
                if (daily > 0f)
                {
                    totalBaseDaily += daily;
                    if (tank == null)
                    {
                        nonTankerDaily += daily;
                    }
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
            totalBaseDaily,
            nonTankerDaily,
            proj.TankerNutritionStates,
            projectedIntoAutoFeedTanksNutrition: 0f,
            HumanTankerMod.Settings);
    }
}

[HarmonyPatch(typeof(JobDriver_PrepareCaravan_GatherItems), "MakeNewToils")]
public static class Patch_JobDriver_PrepareCaravan_GatherItems_RouteToTank
{
    public static IEnumerable<Toil> Postfix(IEnumerable<Toil> toils, JobDriver_PrepareCaravan_GatherItems __instance)
    {
        foreach (Toil toil in toils)
        {
            yield return toil;
        }

        Toil routeToTank = ToilMaker.MakeToil("RouteCaravanLiquidToTank");
        routeToTank.defaultCompleteMode = ToilCompleteMode.Instant;
        routeToTank.initAction = () =>
        {
            Pawn? carrier = __instance.Carrier;
            if (carrier != null)
            {
                CaravanProjectionContext.RouteOwnInventoryLiquidsIntoTank(carrier);
            }
        };
        yield return routeToTank;
    }
}

[HarmonyPatch(typeof(CaravanMaker), nameof(CaravanMaker.MakeCaravan), typeof(IEnumerable<Pawn>), typeof(Faction), typeof(PlanetTile), typeof(bool))]
public static class Patch_CaravanMaker_MakeCaravan_FillTanks
{
    public static void Postfix(Caravan? __result, bool __runOriginal)
    {
        if (!__runOriginal || __result == null)
        {
            return;
        }

        CaravanProjectionContext.RouteCaravanLiquidsIntoTanks(__result);
    }
}
