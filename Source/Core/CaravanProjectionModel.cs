using System;
using System.Collections.Generic;

namespace HumanTanker.Core;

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
    public string? ChamberBLiquidDef { get; init; }
    public float ChamberBLiters { get; init; }

    /// <summary>
    /// Already-stored nutritious (non-drug, edible-by-pawn) total nutrition inside the tank before packing.
    /// </summary>
    public float ExistingNutritiousNutrition { get; init; }

    /// <summary>
    /// Minimum days until rot among existing stored nutritious items (float.PositiveInfinity if non-perishable or refrigerated).
    /// </summary>
    public float ExistingNutritiousMinRotDays { get; init; } = float.PositiveInfinity;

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
    public float ProjectedIntoAutoFeedTanksNutrition { get; init; }
    public Dictionary<int, float> ProjectedFillFractionByPawnId { get; } = new();
    public List<CaravanTankerNutritionState> TankerNutritionStates { get; } = new();
}

/// <summary>
/// Pure caravan projection model for Issue #14:
/// Simulates packing selected caravan liquids into compatible caravanners' tanks first
/// (up to each pawn's capacity limit and chamber filters), computes post-fill mass savings,
/// projected tank fill fractions (for MoveSpeed & CarryingCapacity), and exact DaysWorthOfFood
/// accounting for the -15% non-autofeed feeding penalty vs 1.00x Auto-Feed tank nutrition.
/// </summary>
public static class CaravanProjectionModel
{
    public const float InfiniteDaysWorthOfFood = 600f;

    public static CaravanProjectionResult Simulate(
        IReadOnlyList<CaravanTankerSnapshot> tankers,
        IReadOnlyList<CaravanLiquidTransferItem> selectedLiquids,
        TankSettingsModel settings)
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
        float[] stableAutoFeedNut = new float[n];
        float[] rottableAutoFeedNut = new float[n];
        float[] rottableMinDays = new float[n];

        for (int i = 0; i < n; i++)
        {
            CaravanTankerSnapshot t = tankers[i];
            defA[i] = t.ChamberALiquidDef;
            litersA[i] = MathF.Max(0f, t.ChamberALiters);
            defB[i] = t.ChamberBLiquidDef;
            litersB[i] = MathF.Max(0f, t.ChamberBLiters);
            rottableMinDays[i] = float.PositiveInfinity;

            if (t.HasAutoFeed && t.EatsFood && t.ExistingNutritiousNutrition > 0f && t.BaseDailyNutritionNeed > 0f)
            {
                if (t.HasRefrigeration || !float.IsFinite(t.ExistingNutritiousMinRotDays))
                {
                    stableAutoFeedNut[i] += t.ExistingNutritiousNutrition;
                }
                else
                {
                    rottableAutoFeedNut[i] += t.ExistingNutritiousNutrition;
                    rottableMinDays[i] = MathF.Min(rottableMinDays[i], MathF.Max(0f, t.ExistingNutritiousMinRotDays));
                }
            }
        }

        float totalAllocatedLiters = 0f;
        float projectedIntoAutoFeedNut = 0f;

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

                    bool allowA = t.AcceptsChamberA == null || t.AcceptsChamberA(item.DefName);
                    bool allowB = t.IsDualTank && !t.ChambersLinked
                        && (t.AcceptsChamberB == null || t.AcceptsChamberB(item.DefName));

                    TankAllocationPlan plan = DualTankAllocator.PlanInsertion(
                        isDualTank: t.IsDualTank,
                        chambersLinked: t.ChambersLinked,
                        totalCapacityLiters: t.TotalCapacityLiters,
                        capacityLimitFraction: t.CapacityLimitFraction,
                        liquidDefName: item.DefName,
                        itemBaseMass: item.UnitMass,
                        requestedCount: remaining,
                        chamberALiquid: defA[i],
                        chamberAStoredLiters: litersA[i],
                        chamberBLiquid: defB[i],
                        chamberBStoredLiters: litersB[i],
                        chamberAAllowed: allowA,
                        chamberBAllowed: allowB);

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

                    if (t.HasAutoFeed && t.EatsFood && item.IsNutritiousForAutoFeed && item.UnitNutrition > 0f
                        && (t.WillAutoFeedEat == null || t.WillAutoFeedEat(item.DefName)))
                    {
                        float addedNut = plan.TotalAdded * item.UnitNutrition;
                        projectedIntoAutoFeedNut += addedNut;

                        if (t.HasRefrigeration || !item.IsRottable || !float.IsFinite(item.DaysUntilRot))
                        {
                            stableAutoFeedNut[i] += addedNut;
                        }
                        else
                        {
                            rottableAutoFeedNut[i] += addedNut;
                            rottableMinDays[i] = MathF.Min(rottableMinDays[i], MathF.Max(0f, item.DaysUntilRot));
                        }
                    }
                }
            }
        }

        float weightFactor = Math.Clamp(
            float.IsFinite(settings.CaravanTankWeightFactor) ? settings.CaravanTankWeightFactor : 0.5f,
            0f,
            1.5f);
        float massSavings = totalAllocatedLiters * (1f - weightFactor);

        for (int i = 0; i < n; i++)
        {
            CaravanTankerSnapshot t = tankers[i];
            float totalStored = litersA[i] + (t.IsDualTank ? litersB[i] : 0f);
            float fillFrac = t.TotalCapacityLiters > 0f
                ? Math.Clamp(totalStored / t.TotalCapacityLiters, 0f, 1f)
                : 0f;
            result.ProjectedFillFractionByPawnId[t.PawnId] = fillFrac;

            float maxRottableUsable = float.IsFinite(rottableMinDays[i]) && t.BaseDailyNutritionNeed > 0f
                ? MathF.Min(rottableAutoFeedNut[i], rottableMinDays[i] * t.BaseDailyNutritionNeed)
                : rottableAutoFeedNut[i];
            float usableNut = stableAutoFeedNut[i] + MathF.Max(0f, maxRottableUsable);

            result.TankerNutritionStates.Add(new CaravanTankerNutritionState(
                EatsFood: t.EatsFood,
                HasAutoFeed: t.HasAutoFeed,
                BaseDailyNutritionNeed: MathF.Max(0f, t.BaseDailyNutritionNeed),
                UsableAutoFeedTankNutrition: MathF.Max(0f, usableNut)));
        }

        return new CaravanProjectionResult
        {
            MassSavingsKg = massSavings,
            TotalAllocatedLiters = totalAllocatedLiters,
            ProjectedIntoAutoFeedTanksNutrition = projectedIntoAutoFeedNut
        }.CopyStateFrom(result);
    }

    private static CaravanProjectionResult CopyStateFrom(this CaravanProjectionResult target, CaravanProjectionResult source)
    {
        foreach (KeyValuePair<int, float> kvp in source.ProjectedFillFractionByPawnId)
        {
            target.ProjectedFillFractionByPawnId[kvp.Key] = kvp.Value;
        }

        target.TankerNutritionStates.AddRange(source.TankerNutritionStates);
        return target;
    }

    /// <summary>
    /// Computes the caravan's aggregate speed multiplier from all pawns' tanker movement factors
    /// (non-tankers contribute 1.0x; tankers contribute ComputeMoveSpeedFactor at their fill fraction).
    /// </summary>
    public static float ComputeCaravanSpeedFactor(
        int totalPawnCount,
        IReadOnlyList<float> tankerFillFractions,
        TankSettingsModel settings)
    {
        if (totalPawnCount <= 0 || tankerFillFractions == null || tankerFillFractions.Count == 0)
        {
            return 1f;
        }

        int tankersCount = Math.Min(totalPawnCount, tankerFillFractions.Count);
        float sum = (totalPawnCount - tankersCount) * 1f;
        for (int i = 0; i < tankersCount; i++)
        {
            sum += TankMath.ComputeMoveSpeedFactor(settings, tankerFillFractions[i]);
        }

        float avg = sum / totalPawnCount;
        return float.IsFinite(avg) ? Math.Clamp(avg, 0.25f, 1.5f) : 1f;
    }

    /// <summary>
    /// Adjusts vanilla DaysWorthOfFood to accurately reflect:
    /// 1. Tankers without Auto-Feed (or after their Auto-Feed tank empties) suffer FeedingEfficiencyPenalty
    ///    (consuming baseDailyNeed / (1 - penalty) from shared caravan food).
    /// 2. Auto-Feed tankers first consume nutritious liquid from their tank at 1.00x efficiency
    ///    (already-stored tank food adds supply; projected tank food is reserved for that Auto-Feed tanker).
    /// </summary>
    public static float ComputeAdjustedDaysWorthOfFood(
        float vanillaDays,
        float totalBaseDailyNutritionAllPawns,
        float nonTankerBaseDailyNutrition,
        IReadOnlyList<CaravanTankerNutritionState> tankerStates,
        float projectedIntoAutoFeedTanksNutrition,
        TankSettingsModel settings)
    {
        if (!float.IsFinite(vanillaDays) || vanillaDays < 0f)
        {
            return 0f;
        }

        if (totalBaseDailyNutritionAllPawns <= 0.0001f || tankerStates == null || tankerStates.Count == 0)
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

        float vanillaTotalNutrition = vanillaDays * totalBaseDailyNutritionAllPawns;
        float sharedInventoryNutrition = MathF.Max(0f, vanillaTotalNutrition - MathF.Max(0f, projectedIntoAutoFeedTanksNutrition));

        // Build breakpoints (selfDays, extraSharedRateAfterTankEmpties) for Auto-Feed tankers
        float immediateSharedRate = MathF.Max(0f, nonTankerBaseDailyNutrition);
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
