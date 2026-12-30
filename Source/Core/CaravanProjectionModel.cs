using System;
using System.Collections.Generic;

namespace HumanTanker.Core;

public readonly record struct TankFoodBatch(float Nutrition, float RotDays);

public sealed class CaravanTankerSnapshot
{
    public int PawnId { get; init; }
    public float TotalCapacityLiters { get; init; }
    public float CapacityLimitFraction { get; init; } = 1f;
    public bool IsDualTank { get; init; }
    public bool ChambersLinked { get; init; }
    public bool HasAutoFeed { get; init; }
    public bool HasRefrigeration { get; init; }
    public bool EatsFood { get; init; } = true;
    public float BaseDailyNutritionNeed { get; init; }

    public string? ChamberALiquidDef { get; init; }
    public float ChamberALiters { get; init; }
    public int ChamberAPriority { get; init; } = 2;
    public string? ChamberBLiquidDef { get; init; }
    public float ChamberBLiters { get; init; }
    public int ChamberBPriority { get; init; } = 2;

    /// <summary>
    /// Already-stored nutritious (non-drug, edible-by-pawn) batches inside the tank before packing,
    /// kept per-chamber/batch so a fast-rotting paste chamber does not collapse a slow-rotting milk chamber.
    /// </summary>
    public IReadOnlyList<TankFoodBatch>? ExistingNutritiousBatches { get; init; }

    public Func<string, bool>? AcceptsChamberA { get; init; }
    public Func<string, bool>? AcceptsChamberB { get; init; }
    public Func<string, bool>? WillAutoFeedEat { get; init; }
}

public readonly record struct CaravanLiquidTransferItem(
    string DefName,
    float UnitMass,
    float UnitNutrition,
    int Count,
    bool IsNutritiousForAutoFeed,
    bool IsRottable,
    float DaysUntilRot);

public readonly record struct CaravanTankerNutritionState(
    bool EatsFood,
    bool HasAutoFeed,
    float BaseDailyNutritionNeed,
    float UsableAutoFeedTankNutrition);

public sealed class CaravanProjectionResult
{
    public float MassSavingsKg { get; init; }
    public float TotalAllocatedLiters { get; init; }
    public float ProjectedFoodRemovedFromSharedNutrition { get; init; }
    public Dictionary<int, float> ProjectedFillFractionByPawnId { get; } = new();
    public List<CaravanTankerNutritionState> TankerNutritionStates { get; } = new();
}

/// <summary>
/// Pure caravan projection model for Issue #14:
/// - Routes non-food liquids into compatible caravanners' tanks first (up to capacity limits & filters).
/// - Routes nutritious food liquids ONLY into Auto-Feed tankers who will eat them, while reserving
///   non-AutoFeed companions' proportional share of caravan food so companions never starve on the world map.
/// - Computes post-fill mass savings via TankMath.ComputeCaravanMassContribution, projected per-pawn
///   fill fractions, humanlike-only caravan speed multiplier, and exact DaysWorthOfFood with per-batch
///   rot caps and -15% non-autofeed feeding efficiency.
/// </summary>
public static class CaravanProjectionModel
{
    public const float InfiniteDaysWorthOfFood = 600f;

    /// <summary>
    /// Computes the maximum nutritious-liquid nutrition that Auto-Feed tankers may siphon out of shared
    /// caravan inventories without leaving non-AutoFeed companions short of their proportional share,
    /// accounting for usable nutrition already stored inside Auto-Feed tanks.
    /// </summary>
    public static float ComputeMaxSiphonableFoodNutrition(
        float totalSharedInventoryFoodNutrition,
        float autoFeedTankersDailyNeed,
        float otherSharedEatersDailyNeed,
        float existingUsableAutoFeedTankNutrition = 0f)
    {
        if (!float.IsFinite(totalSharedInventoryFoodNutrition) || totalSharedInventoryFoodNutrition <= 0f)
        {
            return 0f;
        }

        if (otherSharedEatersDailyNeed <= 0.0001f)
        {
            return totalSharedInventoryFoodNutrition;
        }

        float totalNeed = MathF.Max(0f, autoFeedTankersDailyNeed) + otherSharedEatersDailyNeed;
        if (totalNeed <= 0.0001f)
        {
            return 0f;
        }

        float existingTankNut = float.IsFinite(existingUsableAutoFeedTankNutrition) && existingUsableAutoFeedTankNutrition > 0f
            ? existingUsableAutoFeedTankNutrition
            : 0f;
        float combinedFoodPool = totalSharedInventoryFoodNutrition + existingTankNut;
        float companionReserve = MathF.Min(
            totalSharedInventoryFoodNutrition,
            combinedFoodPool * (otherSharedEatersDailyNeed / totalNeed));
        return MathF.Max(0f, totalSharedInventoryFoodNutrition - companionReserve);
    }

    public static CaravanProjectionResult Simulate(
        IReadOnlyList<CaravanTankerSnapshot> tankers,
        IReadOnlyList<CaravanLiquidTransferItem> selectedLiquids,
        TankSettingsModel settings,
        float otherSharedEatersDailyNutrition = 0f,
        float nonLiquidCaravanFoodNutrition = 0f)
    {
        CaravanProjectionResult result = new();
        if (tankers == null || tankers.Count == 0)
        {
            return result;
        }

        int n = tankers.Count;
        string?[] defA = new string?[n];
        float[] litersA = new float[n];
        string?[] defB = new string?[n];
        float[] litersB = new float[n];
        List<TankFoodBatch>[] batches = new List<TankFoodBatch>[n];

        float autoFeedDailyTotal = 0f;
        float nonAutoFeedTankerDailyTotal = 0f;

        for (int i = 0; i < n; i++)
        {
            CaravanTankerSnapshot t = tankers[i];
            defA[i] = t.ChamberALiquidDef;
            litersA[i] = MathF.Max(0f, t.ChamberALiters);
            defB[i] = t.ChamberBLiquidDef;
            litersB[i] = MathF.Max(0f, t.ChamberBLiters);
            batches[i] = new List<TankFoodBatch>(4);

            if (t.EatsFood && t.BaseDailyNutritionNeed > 0f)
            {
                if (t.HasAutoFeed)
                {
                    autoFeedDailyTotal += t.BaseDailyNutritionNeed;
                }
                else
                {
                    nonAutoFeedTankerDailyTotal += t.BaseDailyNutritionNeed;
                }
            }

            if (t.HasAutoFeed && t.EatsFood && t.ExistingNutritiousBatches != null)
            {
                for (int b = 0; b < t.ExistingNutritiousBatches.Count; b++)
                {
                    TankFoodBatch batch = t.ExistingNutritiousBatches[b];
                    if (batch.Nutrition > 0f)
                    {
                        float effectiveRot = t.HasRefrigeration ? float.PositiveInfinity : MathF.Max(0f, batch.RotDays);
                        batches[i].Add(new TankFoodBatch(batch.Nutrition, effectiveRot));
                    }
                }
            }
        }

        float totalLiquidFoodNutrition = 0f;
        if (selectedLiquids != null)
        {
            for (int itemIdx = 0; itemIdx < selectedLiquids.Count; itemIdx++)
            {
                CaravanLiquidTransferItem item = selectedLiquids[itemIdx];
                if (item.Count > 0 && item.IsNutritiousForAutoFeed && item.UnitNutrition > 0f)
                {
                    totalLiquidFoodNutrition += item.Count * item.UnitNutrition;
                }
            }
        }

        float existingUsableAutoFeedTotal = 0f;
        for (int i = 0; i < n; i++)
        {
            if (tankers[i].HasAutoFeed && tankers[i].EatsFood)
            {
                existingUsableAutoFeedTotal += ComputeUsableNutritionBeforeRot(batches[i], tankers[i].BaseDailyNutritionNeed);
            }
        }

        float totalAllFoodNutrition = MathF.Max(0f, nonLiquidCaravanFoodNutrition) + totalLiquidFoodNutrition;
        float combinedOtherEatersDaily = MathF.Max(0f, otherSharedEatersDailyNutrition) + nonAutoFeedTankerDailyTotal;
        float remainingSiphonableFoodNut = ComputeMaxSiphonableFoodNutrition(
            totalAllFoodNutrition,
            autoFeedDailyTotal,
            combinedOtherEatersDaily,
            existingUsableAutoFeedTotal);

        float totalAllocatedLiters = 0f;
        float projectedFoodRemovedFromShared = 0f;

        if (selectedLiquids != null)
        {
            for (int itemIdx = 0; itemIdx < selectedLiquids.Count; itemIdx++)
            {
                CaravanLiquidTransferItem item = selectedLiquids[itemIdx];
                if (item.Count <= 0 || string.IsNullOrWhiteSpace(item.DefName))
                {
                    continue;
                }

                float unitLiters = TankMath.ComputeUnitLiters(item.UnitMass);
                int remaining = item.Count;

                for (int i = 0; i < n && remaining > 0; i++)
                {
                    CaravanTankerSnapshot t = tankers[i];
                    if (t.TotalCapacityLiters <= 0f)
                    {
                        continue;
                    }

                    int requestCount = remaining;

                    // Do not trap edible caravan food in non-AutoFeed tanks or tanks that won't eat it,
                    // and reserve shared companions' proportional food share so nobody starves on the world map.
                    if (item.IsNutritiousForAutoFeed && item.UnitNutrition > 0f)
                    {
                        if (!t.HasAutoFeed || !t.EatsFood || (t.WillAutoFeedEat != null && !t.WillAutoFeedEat(item.DefName)))
                        {
                            continue;
                        }

                        if (float.IsFinite(remainingSiphonableFoodNut))
                        {
                            int maxByReserve = (int)MathF.Floor((remainingSiphonableFoodNut + 0.0001f) / item.UnitNutrition);
                            if (maxByReserve <= 0)
                            {
                                break;
                            }

                            requestCount = Math.Min(requestCount, maxByReserve);
                        }
                    }

                    bool allowA = t.AcceptsChamberA == null || t.AcceptsChamberA(item.DefName);
                    bool allowB = t.IsDualTank && !t.ChambersLinked
                        && (t.AcceptsChamberB == null || t.AcceptsChamberB(item.DefName));
                    bool preferB = allowB && (!allowA || t.ChamberBPriority > t.ChamberAPriority);

                    TankAllocationPlan plan = DualTankAllocator.PlanInsertion(
                        isDualTank: t.IsDualTank,
                        chambersLinked: t.ChambersLinked,
                        totalCapacityLiters: t.TotalCapacityLiters,
                        capacityLimitFraction: t.CapacityLimitFraction,
                        liquidDefName: item.DefName,
                        itemBaseMass: item.UnitMass,
                        requestedCount: requestCount,
                        chamberALiquid: defA[i],
                        chamberAStoredLiters: litersA[i],
                        chamberBLiquid: defB[i],
                        chamberBStoredLiters: litersB[i],
                        chamberAAllowed: allowA,
                        chamberBAllowed: allowB,
                        preferChamberBWhenBothEmpty: preferB);

                    if (plan.TotalAdded <= 0)
                    {
                        continue;
                    }

                    if (plan.AddToChamberA > 0)
                    {
                        defA[i] ??= item.DefName;
                        litersA[i] += plan.AddToChamberA * unitLiters;
                    }

                    if (plan.AddToChamberB > 0)
                    {
                        defB[i] ??= item.DefName;
                        litersB[i] += plan.AddToChamberB * unitLiters;
                    }

                    remaining -= plan.TotalAdded;
                    float addedLiters = plan.TotalAdded * unitLiters;
                    totalAllocatedLiters += addedLiters;

                    if (item.IsNutritiousForAutoFeed && item.UnitNutrition > 0f)
                    {
                        float addedNut = plan.TotalAdded * item.UnitNutrition;
                        projectedFoodRemovedFromShared += addedNut;
                        if (float.IsFinite(remainingSiphonableFoodNut))
                        {
                            remainingSiphonableFoodNut = MathF.Max(0f, remainingSiphonableFoodNut - addedNut);
                        }

                        float effectiveRot = t.HasRefrigeration || !item.IsRottable
                            ? float.PositiveInfinity
                            : MathF.Max(0f, item.DaysUntilRot);
                        batches[i].Add(new TankFoodBatch(addedNut, effectiveRot));
                    }
                }
            }
        }

        float tankMassContribution = TankMath.ComputeCaravanMassContribution(settings, totalAllocatedLiters);
        float massSavings = MathF.Max(0f, totalAllocatedLiters - tankMassContribution);

        CaravanProjectionResult finalResult = new()
        {
            MassSavingsKg = massSavings,
            TotalAllocatedLiters = totalAllocatedLiters,
            ProjectedFoodRemovedFromSharedNutrition = projectedFoodRemovedFromShared
        };

        for (int i = 0; i < n; i++)
        {
            CaravanTankerSnapshot t = tankers[i];
            float totalStored = litersA[i] + (t.IsDualTank ? litersB[i] : 0f);
            float fillFrac = t.TotalCapacityLiters > 0f
                ? Math.Clamp(totalStored / t.TotalCapacityLiters, 0f, 1f)
                : 0f;
            finalResult.ProjectedFillFractionByPawnId[t.PawnId] = fillFrac;

            float usableNut = ComputeUsableNutritionBeforeRot(batches[i], t.BaseDailyNutritionNeed);
            finalResult.TankerNutritionStates.Add(new CaravanTankerNutritionState(
                EatsFood: t.EatsFood,
                HasAutoFeed: t.HasAutoFeed,
                BaseDailyNutritionNeed: MathF.Max(0f, t.BaseDailyNutritionNeed),
                UsableAutoFeedTankNutrition: usableNut));
        }

        return finalResult;
    }

    /// <summary>
    /// Computes total usable nutrition across multiple food batches with distinct rot horizons,
    /// eating the earliest-rotting batch first so a fast-rotting paste chamber does not collapse
    /// a slow-rotting milk chamber in a Dual Tank.
    /// </summary>
    public static float ComputeUsableNutritionBeforeRot(IReadOnlyList<TankFoodBatch> batches, float dailyNeed)
    {
        if (batches == null || batches.Count == 0 || dailyNeed <= 0.0001f)
        {
            return 0f;
        }

        List<TankFoodBatch> sorted = new(batches.Count);
        for (int i = 0; i < batches.Count; i++)
        {
            if (batches[i].Nutrition > 0f)
            {
                sorted.Add(batches[i]);
            }
        }

        if (sorted.Count == 0)
        {
            return 0f;
        }

        sorted.Sort((a, b) => a.RotDays.CompareTo(b.RotDays));

        float elapsedDays = 0f;
        float totalUsableNut = 0f;

        for (int i = 0; i < sorted.Count; i++)
        {
            TankFoodBatch batch = sorted[i];
            if (!float.IsFinite(batch.RotDays))
            {
                totalUsableNut += batch.Nutrition;
                elapsedDays += batch.Nutrition / dailyNeed;
            }
            else
            {
                float maxAdditionalDays = MathF.Max(0f, batch.RotDays - elapsedDays);
                float batchDays = batch.Nutrition / dailyNeed;
                float usableDays = MathF.Min(batchDays, maxAdditionalDays);
                totalUsableNut += usableDays * dailyNeed;
                elapsedDays += usableDays;
            }
        }

        return totalUsableNut;
    }

    /// <summary>
    /// Computes the caravan's aggregate speed multiplier across non-downed humanlike pawns
    /// (matching vanilla CaravanTicksPerMoveUtility humanlike averaging; animals and downed pawns excluded).
    /// </summary>
    public static float ComputeCaravanSpeedFactor(
        int activeHumanlikeCount,
        IReadOnlyList<float> activeTankerFillFractions,
        TankSettingsModel settings)
    {
        if (activeHumanlikeCount <= 0 || activeTankerFillFractions == null || activeTankerFillFractions.Count == 0)
        {
            return 1f;
        }

        int tankersCount = Math.Min(activeHumanlikeCount, activeTankerFillFractions.Count);
        float sum = (activeHumanlikeCount - tankersCount) * 1f;
        for (int i = 0; i < tankersCount; i++)
        {
            sum += TankMath.ComputeMoveSpeedFactor(settings, activeTankerFillFractions[i]);
        }

        float avg = sum / activeHumanlikeCount;
        return float.IsFinite(avg) ? Math.Clamp(avg, 0.25f, 1.5f) : 1f;
    }

    /// <summary>
    /// Adjusts vanilla DaysWorthOfFood to accurately reflect:
    /// 1. Tankers without Auto-Feed (or after their Auto-Feed tank empties) suffer FeedingEfficiencyPenalty
    ///    (consuming baseDailyNeed / (1 - penalty) from shared caravan food).
    /// 2. Auto-Feed tankers first consume nutritious liquid from their tank at 1.00x efficiency
    ///    (already-stored tank food adds supply; projected tank food is subtracted from shared inventory).
    /// </summary>
    public static float ComputeAdjustedDaysWorthOfFood(
        float vanillaDays,
        float totalSharedEatersBaseDailyNutrition,
        float nonTankerSharedEatersBaseDailyNutrition,
        IReadOnlyList<CaravanTankerNutritionState> tankerStates,
        float projectedFoodRemovedFromSharedNutrition,
        TankSettingsModel settings)
    {
        if (!float.IsFinite(vanillaDays) || vanillaDays < 0f)
        {
            return 0f;
        }

        if (totalSharedEatersBaseDailyNutrition <= 0.0001f || tankerStates == null || tankerStates.Count == 0)
        {
            return vanillaDays;
        }

        if (vanillaDays >= InfiniteDaysWorthOfFood)
        {
            return InfiniteDaysWorthOfFood;
        }

        float penalty = Math.Clamp(
            float.IsFinite(settings.FeedingEfficiencyPenalty) ? settings.FeedingEfficiencyPenalty : 0.15f,
            0f,
            0.75f);
        float nonAutoFeedEfficiency = MathF.Max(0.10f, 1f - penalty);

        float vanillaTotalNutrition = vanillaDays * totalSharedEatersBaseDailyNutrition;
        float sharedInventoryNutrition = MathF.Max(0f, vanillaTotalNutrition - MathF.Max(0f, projectedFoodRemovedFromSharedNutrition));

        float immediateSharedRate = MathF.Max(0f, nonTankerSharedEatersBaseDailyNutrition);
        List<(float SelfDays, float RateAfter)> autoFeedBreakpoints = new(tankerStates.Count);

        for (int i = 0; i < tankerStates.Count; i++)
        {
            CaravanTankerNutritionState state = tankerStates[i];
            if (!state.EatsFood || state.BaseDailyNutritionNeed <= 0.0001f)
            {
                continue;
            }

            float sharedRate = state.BaseDailyNutritionNeed / nonAutoFeedEfficiency;
            if (state.HasAutoFeed && state.UsableAutoFeedTankNutrition > 0.0001f)
            {
                float selfDays = state.UsableAutoFeedTankNutrition / state.BaseDailyNutritionNeed;
                autoFeedBreakpoints.Add((selfDays, sharedRate));
            }
            else
            {
                immediateSharedRate += sharedRate;
            }
        }

        if (autoFeedBreakpoints.Count == 0)
        {
            if (immediateSharedRate <= 0.0001f)
            {
                return InfiniteDaysWorthOfFood;
            }

            return MathF.Min(InfiniteDaysWorthOfFood, sharedInventoryNutrition / immediateSharedRate);
        }

        autoFeedBreakpoints.Sort((a, b) => a.SelfDays.CompareTo(b.SelfDays));

        float elapsedDays = 0f;
        float remainingShared = sharedInventoryNutrition;
        float currentRate = immediateSharedRate;

        for (int i = 0; i < autoFeedBreakpoints.Count; i++)
        {
            float nextTime = autoFeedBreakpoints[i].SelfDays;
            float span = nextTime - elapsedDays;
            if (span > 0f)
            {
                if (currentRate > 0.0001f)
                {
                    float maxDaysOnRemaining = remainingShared / currentRate;
                    if (maxDaysOnRemaining <= span)
                    {
                        return MathF.Min(InfiniteDaysWorthOfFood, elapsedDays + maxDaysOnRemaining);
                    }

                    remainingShared -= span * currentRate;
                }

                elapsedDays = nextTime;
            }

            currentRate += autoFeedBreakpoints[i].RateAfter;
        }

        if (currentRate <= 0.0001f)
        {
            return InfiniteDaysWorthOfFood;
        }

        float tailDays = remainingShared / currentRate;
        return MathF.Min(InfiniteDaysWorthOfFood, elapsedDays + tailDays);
    }
}
