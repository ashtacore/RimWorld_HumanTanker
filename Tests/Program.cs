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
        TankSettingsModel low = new()
        {
            BaseCapacityLiters = -50f,
            DualTankCapacityMultiplier = 0.2f,
            CompressionValveMultiplier = 0.1f,
            FeedingEfficiencyPenalty = -1f,
            MoveSpeedAt0Pct = -10f,
            MoveSpeedAt25Pct = -10f,
            MoveSpeedAt50Pct = -10f,
            MoveSpeedAt75Pct = -10f,
            MoveSpeedAt100Pct = -5f,
            CarryCapacityPenaltyAt100Pct = -2f,
            CaravanTankWeightFactor = -0.5f,
            RefrigeratedComfyTempShift = -10f,
            AutoFeedThreshold = 0.01f,
            ChemfuelExplosionMaxRadius = 0.1f,
            CompressedChemfuelExplosionMultiplier = 0.5f,
            BoneShrapnelExtraRadius = -1f,
            RefuelSpeedMultiplier = 0.2f,
            FermentationDays = 0.1f
        };
        low.ClampAll();

        AssertEqual(2f, low.BaseCapacityLiters, "low.BaseCapacityLiters");
        AssertEqual(1f, low.DualTankCapacityMultiplier, "low.DualTankCapacityMultiplier");
        AssertEqual(1f, low.CompressionValveMultiplier, "low.CompressionValveMultiplier");
        AssertEqual(0f, low.FeedingEfficiencyPenalty, "low.FeedingEfficiencyPenalty");
        AssertEqual(-0.50f, low.MoveSpeedAt0Pct, "low.MoveSpeedAt0Pct");
        AssertEqual(-0.60f, low.MoveSpeedAt25Pct, "low.MoveSpeedAt25Pct");
        AssertEqual(-0.75f, low.MoveSpeedAt50Pct, "low.MoveSpeedAt50Pct");
        AssertEqual(-0.80f, low.MoveSpeedAt75Pct, "low.MoveSpeedAt75Pct");
        AssertEqual(-0.85f, low.MoveSpeedAt100Pct, "low.MoveSpeedAt100Pct");
        AssertEqual(-0.75f, low.CarryCapacityPenaltyAt100Pct, "low.CarryCapacityPenaltyAt100Pct");
        AssertEqual(0f, low.CaravanTankWeightFactor, "low.CaravanTankWeightFactor");
        AssertEqual(0f, low.RefrigeratedComfyTempShift, "low.RefrigeratedComfyTempShift");
        AssertEqual(0.10f, low.AutoFeedThreshold, "low.AutoFeedThreshold");
        AssertEqual(2f, low.ChemfuelExplosionMaxRadius, "low.ChemfuelExplosionMaxRadius");
        AssertEqual(1f, low.CompressedChemfuelExplosionMultiplier, "low.CompressedChemfuelExplosionMultiplier");
        AssertEqual(0f, low.BoneShrapnelExtraRadius, "low.BoneShrapnelExtraRadius");
        AssertEqual(1f, low.RefuelSpeedMultiplier, "low.RefuelSpeedMultiplier");
        AssertEqual(1f, low.FermentationDays, "low.FermentationDays");

        TankSettingsModel high = new()
        {
            BaseCapacityLiters = 500f,
            DualTankCapacityMultiplier = 99f,
            CompressionValveMultiplier = 99f,
            FeedingEfficiencyPenalty = 2f,
            MoveSpeedAt0Pct = 10f,
            MoveSpeedAt25Pct = 10f,
            MoveSpeedAt50Pct = 10f,
            MoveSpeedAt75Pct = 10f,
            MoveSpeedAt100Pct = 10f,
            CarryCapacityPenaltyAt100Pct = 0.5f,
            CaravanTankWeightFactor = 3f,
            RefrigeratedComfyTempShift = 99f,
            AutoFeedThreshold = 0.99f,
            ChemfuelExplosionMaxRadius = 99f,
            CompressedChemfuelExplosionMultiplier = 5f,
            BoneShrapnelExtraRadius = 99f,
            RefuelSpeedMultiplier = 99f,
            FermentationDays = 100f
        };
        high.ClampAll();

        AssertEqual(50f, high.BaseCapacityLiters, "high.BaseCapacityLiters");
        AssertEqual(4f, high.DualTankCapacityMultiplier, "high.DualTankCapacityMultiplier");
        AssertEqual(4f, high.CompressionValveMultiplier, "high.CompressionValveMultiplier");
        AssertEqual(0.50f, high.FeedingEfficiencyPenalty, "high.FeedingEfficiencyPenalty");
        AssertEqual(0.50f, high.MoveSpeedAt0Pct, "high.MoveSpeedAt0Pct");
        AssertEqual(0.50f, high.MoveSpeedAt25Pct, "high.MoveSpeedAt25Pct");
        AssertEqual(0.50f, high.MoveSpeedAt50Pct, "high.MoveSpeedAt50Pct");
        AssertEqual(0.50f, high.MoveSpeedAt75Pct, "high.MoveSpeedAt75Pct");
        AssertEqual(0.50f, high.MoveSpeedAt100Pct, "high.MoveSpeedAt100Pct");
        AssertEqual(0f, high.CarryCapacityPenaltyAt100Pct, "high.CarryCapacityPenaltyAt100Pct");
        AssertEqual(1f, high.CaravanTankWeightFactor, "high.CaravanTankWeightFactor");
        AssertEqual(25f, high.RefrigeratedComfyTempShift, "high.RefrigeratedComfyTempShift");
        AssertEqual(0.80f, high.AutoFeedThreshold, "high.AutoFeedThreshold");
        AssertEqual(15f, high.ChemfuelExplosionMaxRadius, "high.ChemfuelExplosionMaxRadius");
        AssertEqual(2f, high.CompressedChemfuelExplosionMultiplier, "high.CompressedChemfuelExplosionMultiplier");
        AssertEqual(5f, high.BoneShrapnelExtraRadius, "high.BoneShrapnelExtraRadius");
        AssertEqual(4f, high.RefuelSpeedMultiplier, "high.RefuelSpeedMultiplier");
        AssertEqual(20f, high.FermentationDays, "high.FermentationDays");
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
            DualTankCapacityMultiplier = 3f,
            CompressionValveMultiplier = 3f,
            FeedingEfficiencyPenalty = 0.4f,
            MoveSpeedAt0Pct = 0.3f,
            MoveSpeedAt25Pct = -0.1f,
            MoveSpeedAt50Pct = -0.2f,
            MoveSpeedAt75Pct = -0.3f,
            MoveSpeedAt100Pct = -0.6f,
            CarryCapacityPenaltyAt100Pct = -0.5f,
            CaravanTankWeightFactor = 0.9f,
            RefrigeratedComfyTempShift = 15f,
            AutoFeedThreshold = 0.5f,
            ChemfuelExplosionMaxRadius = 12f,
            CompressedChemfuelExplosionMultiplier = 1.8f,
            BoneShrapnelExtraRadius = 3.5f,
            RefuelSpeedMultiplier = 2.5f,
            FermentationDays = 10f,
            EnableMoodThought = false,
            EnableDedicatedWorkTypes = true,
            DebugLogging = true
        };

        model.ResetToDefaults();

        AssertEqual(TankSettingsModel.DefaultBaseCapacityLiters, model.BaseCapacityLiters, nameof(model.BaseCapacityLiters));
        AssertEqual(TankSettingsModel.DefaultDualTankCapacityMultiplier, model.DualTankCapacityMultiplier, nameof(model.DualTankCapacityMultiplier));
        AssertEqual(TankSettingsModel.DefaultCompressionValveMultiplier, model.CompressionValveMultiplier, nameof(model.CompressionValveMultiplier));
        AssertEqual(TankSettingsModel.DefaultFeedingEfficiencyPenalty, model.FeedingEfficiencyPenalty, nameof(model.FeedingEfficiencyPenalty));
        AssertEqual(TankSettingsModel.DefaultMoveSpeedAt0Pct, model.MoveSpeedAt0Pct, nameof(model.MoveSpeedAt0Pct));
        AssertEqual(TankSettingsModel.DefaultMoveSpeedAt25Pct, model.MoveSpeedAt25Pct, nameof(model.MoveSpeedAt25Pct));
        AssertEqual(TankSettingsModel.DefaultMoveSpeedAt50Pct, model.MoveSpeedAt50Pct, nameof(model.MoveSpeedAt50Pct));
        AssertEqual(TankSettingsModel.DefaultMoveSpeedAt75Pct, model.MoveSpeedAt75Pct, nameof(model.MoveSpeedAt75Pct));
        AssertEqual(TankSettingsModel.DefaultMoveSpeedAt100Pct, model.MoveSpeedAt100Pct, nameof(model.MoveSpeedAt100Pct));
        AssertEqual(TankSettingsModel.DefaultCarryCapacityPenaltyAt100Pct, model.CarryCapacityPenaltyAt100Pct, nameof(model.CarryCapacityPenaltyAt100Pct));
        AssertEqual(TankSettingsModel.DefaultCaravanTankWeightFactor, model.CaravanTankWeightFactor, nameof(model.CaravanTankWeightFactor));
        AssertEqual(TankSettingsModel.DefaultRefrigeratedComfyTempShift, model.RefrigeratedComfyTempShift, nameof(model.RefrigeratedComfyTempShift));
        AssertEqual(TankSettingsModel.DefaultAutoFeedThreshold, model.AutoFeedThreshold, nameof(model.AutoFeedThreshold));
        AssertEqual(TankSettingsModel.DefaultChemfuelExplosionMaxRadius, model.ChemfuelExplosionMaxRadius, nameof(model.ChemfuelExplosionMaxRadius));
        AssertEqual(TankSettingsModel.DefaultCompressedChemfuelExplosionMultiplier, model.CompressedChemfuelExplosionMultiplier, nameof(model.CompressedChemfuelExplosionMultiplier));
        AssertEqual(TankSettingsModel.DefaultBoneShrapnelExtraRadius, model.BoneShrapnelExtraRadius, nameof(model.BoneShrapnelExtraRadius));
        AssertEqual(TankSettingsModel.DefaultRefuelSpeedMultiplier, model.RefuelSpeedMultiplier, nameof(model.RefuelSpeedMultiplier));
        AssertEqual(TankSettingsModel.DefaultFermentationDays, model.FermentationDays, nameof(model.FermentationDays));
        AssertEqual(TankSettingsModel.DefaultEnableMoodThought, model.EnableMoodThought, nameof(model.EnableMoodThought));
        AssertEqual(TankSettingsModel.DefaultEnableDedicatedWorkTypes, model.EnableDedicatedWorkTypes, nameof(model.EnableDedicatedWorkTypes));
        AssertEqual(TankSettingsModel.DefaultDebugLogging, model.DebugLogging, nameof(model.DebugLogging));
    }
}
