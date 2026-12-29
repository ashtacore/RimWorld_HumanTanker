using System;
using System.Collections.Generic;
using HumanTanker.Core;

namespace HumanTanker.Tests;

internal static class Program
{
    private static int _passed;
    private static int _failed;

    private static int Main()
    {
        Run("Settings clamping enforces valid bounds for out-of-range values", TestSettingsClampingBounds);
        Run("Settings clamping replaces NaN and Infinity with safe defaults", TestSettingsNonFiniteFallback);
        Run("Settings ResetToDefaults restores all documented defaults after mutation", TestSettingsResetToDefaults);

        Console.WriteLine();
        Console.WriteLine($"HumanTanker.Tests: {_passed} passed, {_failed} failed.");
        return _failed == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            Console.WriteLine($"[PASS] {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"[FAIL] {name}: {ex.Message}");
        }
    }

    private static void AssertEqual<T>(T expected, T actual, string context)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
        {
            throw new InvalidOperationException($"{context}: expected <{expected}>, got <{actual}>.");
        }
    }

    private static void TestSettingsClampingBounds()
    {
        TankSettingsModel model = new()
        {
            BaseCapacityLiters = -50f,
            DualTankCapacityMultiplier = 99f,
            CompressionValveMultiplier = 0.1f,
            FeedingEfficiencyPenalty = 2f,
            MoveSpeedAt0Pct = 10f,
            MoveSpeedAt100Pct = -5f,
            CarryCapacityPenaltyAt100Pct = 0.5f,
            CaravanTankWeightFactor = 3f,
            RefrigeratedComfyTempShift = -10f,
            AutoFeedThreshold = 0.99f,
            ChemfuelExplosionMaxRadius = 0.1f,
            CompressedChemfuelExplosionMultiplier = 5f,
            BoneShrapnelExtraRadius = -1f,
            RefuelSpeedMultiplier = 0.2f,
            FermentationDays = 100f
        };

        model.ClampAll();

        AssertEqual(2f, model.BaseCapacityLiters, nameof(model.BaseCapacityLiters));
        AssertEqual(4f, model.DualTankCapacityMultiplier, nameof(model.DualTankCapacityMultiplier));
        AssertEqual(1f, model.CompressionValveMultiplier, nameof(model.CompressionValveMultiplier));
        AssertEqual(0.50f, model.FeedingEfficiencyPenalty, nameof(model.FeedingEfficiencyPenalty));
        AssertEqual(0.50f, model.MoveSpeedAt0Pct, nameof(model.MoveSpeedAt0Pct));
        AssertEqual(-0.85f, model.MoveSpeedAt100Pct, nameof(model.MoveSpeedAt100Pct));
        AssertEqual(0f, model.CarryCapacityPenaltyAt100Pct, nameof(model.CarryCapacityPenaltyAt100Pct));
        AssertEqual(1f, model.CaravanTankWeightFactor, nameof(model.CaravanTankWeightFactor));
        AssertEqual(0f, model.RefrigeratedComfyTempShift, nameof(model.RefrigeratedComfyTempShift));
        AssertEqual(0.80f, model.AutoFeedThreshold, nameof(model.AutoFeedThreshold));
        AssertEqual(2f, model.ChemfuelExplosionMaxRadius, nameof(model.ChemfuelExplosionMaxRadius));
        AssertEqual(2f, model.CompressedChemfuelExplosionMultiplier, nameof(model.CompressedChemfuelExplosionMultiplier));
        AssertEqual(0f, model.BoneShrapnelExtraRadius, nameof(model.BoneShrapnelExtraRadius));
        AssertEqual(1f, model.RefuelSpeedMultiplier, nameof(model.RefuelSpeedMultiplier));
        AssertEqual(20f, model.FermentationDays, nameof(model.FermentationDays));
    }

    private static void TestSettingsNonFiniteFallback()
    {
        TankSettingsModel model = new()
        {
            BaseCapacityLiters = float.NaN,
            MoveSpeedAt100Pct = float.NegativeInfinity,
            CaravanTankWeightFactor = float.PositiveInfinity,
            FermentationDays = float.NaN
        };

        model.ClampAll();

        AssertEqual(TankSettingsModel.DefaultBaseCapacityLiters, model.BaseCapacityLiters, nameof(model.BaseCapacityLiters));
        AssertEqual(TankSettingsModel.DefaultMoveSpeedAt100Pct, model.MoveSpeedAt100Pct, nameof(model.MoveSpeedAt100Pct));
        AssertEqual(TankSettingsModel.DefaultCaravanTankWeightFactor, model.CaravanTankWeightFactor, nameof(model.CaravanTankWeightFactor));
        AssertEqual(TankSettingsModel.DefaultFermentationDays, model.FermentationDays, nameof(model.FermentationDays));
    }

    private static void TestSettingsResetToDefaults()
    {
        TankSettingsModel model = new()
        {
            BaseCapacityLiters = 42f,
            EnableMoodThought = false,
            EnableDedicatedWorkTypes = true,
            DebugLogging = true
        };

        model.ResetToDefaults();

        AssertEqual(TankSettingsModel.DefaultBaseCapacityLiters, model.BaseCapacityLiters, nameof(model.BaseCapacityLiters));
        AssertEqual(TankSettingsModel.DefaultEnableMoodThought, model.EnableMoodThought, nameof(model.EnableMoodThought));
        AssertEqual(TankSettingsModel.DefaultEnableDedicatedWorkTypes, model.EnableDedicatedWorkTypes, nameof(model.EnableDedicatedWorkTypes));
        AssertEqual(TankSettingsModel.DefaultDebugLogging, model.DebugLogging, nameof(model.DebugLogging));
    }
}
