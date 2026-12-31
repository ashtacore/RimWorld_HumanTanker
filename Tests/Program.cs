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
        Run("TankMath computes 10L default capacities across vanilla liquids and upgrades", TestTankCapacityAndMass);
        Run("TankMath interpolates movement speed and carry capacity curves accurately", TestMovementAndCarryCurves);
        Run("TankMath applies caravan weight factor and non-autofeed feeding penalty", TestCaravanMassAndNutrition);
        Run("DualTankAllocator handles single, linked dual, and independent dual chambers", TestDualTankAllocator);
        Run("KidneySurgeryRules allows missing slot, harvests intact, and blocks zero-kidney", TestKidneySurgeryRules);
        Run("TankAttachmentLogic enforces install eligibility, Auto-Feed trigger, Refrigeration shift, and Fermentation", TestTankAttachmentLogic);
        Run("LiquidFilterRules identifies vanilla/modded liquids and enforces refrigerated PipeNet pull guard", TestLiquidFilterRules);
        Run("BulkHaulPlanner batches nearest stacks up to capacity and guards ingest/refuel durations", TestBulkHaulPlanner);
        Run("LivingVatRules enforces Emergency Vent and anti-thrash Living Vat draw guards", TestLivingVatRules);
        Run("ChemfuelExplosionCalculator scales blast, compression bonus, shrapnel radius, and hit-part gating", TestChemfuelExplosion);
        Run("TankerWorkPriorityRules respects player work priority, forced orders, and starvation grace", TestTankerWorkPriorityRules);
        Run("PrisonerTankWorkRules gates prisoner tanker jobs on safety, health, and breaking state", TestPrisonerTankWorkRules);
        Run("PipeNetTransferRules prevents VENP spoilage, excludes Feeder pump-back, and enforces cooldown hysteresis", TestPipeNetTransferRules);
        Run("EqualMilkingRules gates hand vs machine milking and resolves multi-net EM containers", TestEqualMilkingRules);
        Run("HoseVisualModel maps liquid colors, gates active hose jobs, and evaluates Bezier sag", TestHoseVisualModel);
        Run("TankJobGuardRules enforces mid-job FailOn safety across vat, fill, dispense, refuel, and pipe jobs", TestTankJobGuardRules);
        Run("FermentationRegistry seeds vanilla Wort->Beer, registers modded liquids, rejects solids, and scales yield/days", TestFermentationRegistry);
        Run("CaravanProjectionModel simulates tank-first packing, mass/speed projections, and Auto-Feed vs -15% nutrition", TestCaravanProjectionModel);
        Run("DirectTankFeedRules enforces Multi-Feeder ports, drafted combat protection, and pressurized feed speed", TestDirectTankFeedRules);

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

    private static void AssertNear(float expected, float actual, float tolerance, string context)
    {
        if (MathF.Abs(expected - actual) > tolerance)
        {
            throw new InvalidOperationException($"{context}: expected <{expected}> +/- {tolerance}, got <{actual}>.");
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

    private static void TestTankCapacityAndMass()
    {
        TankSettingsModel settings = new();

        AssertNear(10f, TankMath.ComputeTotalCapacityLiters(settings, false, false), 0.001f, "Basic tank 10L");
        AssertNear(20f, TankMath.ComputeTotalCapacityLiters(settings, true, false), 0.001f, "Dual tank 20L");
        AssertNear(20f, TankMath.ComputeTotalCapacityLiters(settings, false, true), 0.001f, "Basic + Compression 20L");
        AssertNear(40f, TankMath.ComputeTotalCapacityLiters(settings, true, true), 0.001f, "Dual + Compression 40L");

        AssertEqual(200, TankMath.ComputeMaxUnitsForCapacity(10f, 0.05f), "10L Chemfuel units");
        AssertEqual(222, TankMath.ComputeMaxUnitsForCapacity(10f, 0.045f), "10L Milk units");
        AssertEqual(22, TankMath.ComputeMaxUnitsForCapacity(10f, 0.44f), "10L Nutrient Paste units");
        AssertEqual(0, TankMath.ComputeMaxUnitsForCapacity(0f, 0.05f), "0L capacity");
    }

    private static void TestMovementAndCarryCurves()
    {
        TankSettingsModel settings = new();

        AssertNear(1.15f, TankMath.ComputeMoveSpeedFactor(settings, 0f), 0.001f, "MoveSpeed 0%");
        AssertNear(1.075f, TankMath.ComputeMoveSpeedFactor(settings, 0.125f), 0.001f, "MoveSpeed 12.5%");
        AssertNear(1.00f, TankMath.ComputeMoveSpeedFactor(settings, 0.25f), 0.001f, "MoveSpeed 25%");
        AssertNear(0.88f, TankMath.ComputeMoveSpeedFactor(settings, 0.50f), 0.001f, "MoveSpeed 50%");
        AssertNear(0.75f, TankMath.ComputeMoveSpeedFactor(settings, 0.75f), 0.001f, "MoveSpeed 75%");
        AssertNear(0.60f, TankMath.ComputeMoveSpeedFactor(settings, 1.00f), 0.001f, "MoveSpeed 100%");

        AssertNear(1.00f, TankMath.ComputeCarryCapacityFactor(settings, 0f), 0.001f, "Carry 0% no empty buff");
        AssertNear(1.00f, TankMath.ComputeCarryCapacityFactor(settings, 0.25f), 0.001f, "Carry 25%");
        AssertNear(0.65f, TankMath.ComputeCarryCapacityFactor(settings, 1.00f), 0.001f, "Carry 100%");
    }

    private static void TestCaravanMassAndNutrition()
    {
        TankSettingsModel settings = new();

        AssertNear(5f, TankMath.ComputeCaravanMassContribution(settings, 10f), 0.001f, "10L caravan mass at 50%");
        AssertNear(20f, TankMath.ComputeCaravanMassContribution(settings, 40f), 0.001f, "40L caravan mass at 50%");

        AssertNear(0.765f, TankMath.ComputeEffectiveNutrition(settings, 0.90f, isAutoFeed: false), 0.001f, "Normal eating -15%");
        AssertNear(0.90f, TankMath.ComputeEffectiveNutrition(settings, 0.90f, isAutoFeed: true), 0.001f, "Auto-Feed 100%");
    }

    private static void TestDualTankAllocator()
    {
        TankAllocationPlan mismatch = DualTankAllocator.PlanInsertion(
            isDualTank: false, chambersLinked: false, totalCapacityLiters: 10f, capacityLimitFraction: 1f,
            liquidDefName: "Milk", itemBaseMass: 0.045f, requestedCount: 50,
            chamberALiquid: "Chemfuel", chamberAStoredLiters: 5f, chamberBLiquid: null, chamberBStoredLiters: 0f);
        AssertEqual(0, mismatch.TotalAdded, "Basic tank rejects different fluid");

        TankAllocationPlan dualSecond = DualTankAllocator.PlanInsertion(
            isDualTank: true, chambersLinked: false, totalCapacityLiters: 20f, capacityLimitFraction: 1f,
            liquidDefName: "Milk", itemBaseMass: 0.045f, requestedCount: 300,
            chamberALiquid: "Chemfuel", chamberAStoredLiters: 5f, chamberBLiquid: null, chamberBStoredLiters: 0f);
        AssertEqual(0, dualSecond.AddToChamberA, "Dual independent keeps A for Chemfuel");
        AssertEqual(222, dualSecond.AddToChamberB, "Dual independent fills B with 10L Milk");

        TankAllocationPlan dualLinked = DualTankAllocator.PlanInsertion(
            isDualTank: true, chambersLinked: true, totalCapacityLiters: 20f, capacityLimitFraction: 1f,
            liquidDefName: "Chemfuel", itemBaseMass: 0.05f, requestedCount: 500,
            chamberALiquid: "Chemfuel", chamberAStoredLiters: 5f, chamberBLiquid: null, chamberBStoredLiters: 0f);
        AssertEqual(300, dualLinked.AddToChamberA, "Linked dual adds remaining 15L (300 Chemfuel)");
        AssertEqual(0, dualLinked.AddToChamberB, "Linked dual consolidates in A");

        // Unlinked dual tank keeps Chamber A fluid confined to A rather than spilling into empty B
        TankAllocationPlan unlinkedNoSpill = DualTankAllocator.PlanInsertion(
            isDualTank: true, chambersLinked: false, totalCapacityLiters: 20f, capacityLimitFraction: 1f,
            liquidDefName: "Chemfuel", itemBaseMass: 0.05f, requestedCount: 300,
            chamberALiquid: "Chemfuel", chamberAStoredLiters: 5f, chamberBLiquid: null, chamberBStoredLiters: 0f);
        AssertEqual(100, unlinkedNoSpill.AddToChamberA, "Unlinked fills remaining 5L in Chamber A");
        AssertEqual(0, unlinkedNoSpill.AddToChamberB, "Unlinked does not spill A fluid into empty B");

        // Linked dual tank rejects incoming fluid if Chamber B holds a different fluid
        TankAllocationPlan linkedConflictB = DualTankAllocator.PlanInsertion(
            isDualTank: true, chambersLinked: true, totalCapacityLiters: 20f, capacityLimitFraction: 1f,
            liquidDefName: "Chemfuel", itemBaseMass: 0.05f, requestedCount: 100,
            chamberALiquid: "Chemfuel", chamberAStoredLiters: 5f, chamberBLiquid: "Milk", chamberBStoredLiters: 2f);
        AssertEqual(0, linkedConflictB.TotalAdded, "Linked dual rejects conflict in Chamber B");

        // Unlinked dual tank after unlinking >half-full Chamber A respects total capacity invariant
        TankAllocationPlan unlinkedCapTotal = DualTankAllocator.PlanInsertion(
            isDualTank: true, chambersLinked: false, totalCapacityLiters: 20f, capacityLimitFraction: 1f,
            liquidDefName: "Milk", itemBaseMass: 0.05f, requestedCount: 500,
            chamberALiquid: "Chemfuel", chamberAStoredLiters: 16f, chamberBLiquid: null, chamberBStoredLiters: 0f);
        AssertEqual(0, unlinkedCapTotal.AddToChamberA, "Unlinked cap keeps A");
        AssertEqual(80, unlinkedCapTotal.AddToChamberB, "Unlinked cap limits B to remaining 4L (80 units)");

        // Unlinked dual tank respects per-chamber filter (routes Milk to empty B when A disallows Milk)
        TankAllocationPlan splitFilter = DualTankAllocator.PlanInsertion(
            isDualTank: true, chambersLinked: false, totalCapacityLiters: 20f, capacityLimitFraction: 1f,
            liquidDefName: "Milk", itemBaseMass: 0.045f, requestedCount: 100,
            chamberALiquid: null, chamberAStoredLiters: 0f, chamberBLiquid: null, chamberBStoredLiters: 0f,
            chamberAAllowed: false, chamberBAllowed: true, preferChamberBWhenBothEmpty: false);
        AssertEqual(0, splitFilter.AddToChamberA, "Respects Chamber A filter disallowing Milk");
        AssertEqual(100, splitFilter.AddToChamberB, "Routes Milk into allowed empty Chamber B");

        // Unlinked dual tank with both empty & both allowed respects higher-priority Chamber B preference
        TankAllocationPlan preferB = DualTankAllocator.PlanInsertion(
            isDualTank: true, chambersLinked: false, totalCapacityLiters: 20f, capacityLimitFraction: 1f,
            liquidDefName: "Milk", itemBaseMass: 0.045f, requestedCount: 100,
            chamberALiquid: null, chamberAStoredLiters: 0f, chamberBLiquid: null, chamberBStoredLiters: 0f,
            chamberAAllowed: true, chamberBAllowed: true, preferChamberBWhenBothEmpty: true);
        AssertEqual(0, preferB.AddToChamberA, "Skips lower-priority empty Chamber A");
        AssertEqual(100, preferB.AddToChamberB, "Routes to higher-priority empty Chamber B");

        TankAllocationPlan limited = DualTankAllocator.PlanInsertion(
            isDualTank: false, chambersLinked: false, totalCapacityLiters: 10f, capacityLimitFraction: 0.5f,
            liquidDefName: "Chemfuel", itemBaseMass: 0.05f, requestedCount: 200,
            chamberALiquid: null, chamberAStoredLiters: 0f, chamberBLiquid: null, chamberBStoredLiters: 0f);
        AssertEqual(100, limited.AddToChamberA, "Respects 50% capacity slider");
    }

    private static void TestKidneySurgeryRules()
    {
        KidneySurgeryDecision bothIntact = KidneySurgeryRules.EvaluateDualTankSurgery(true, true, KidneySide.Left, false);
        AssertEqual(true, bothIntact.Allowed, "Both intact allowed");
        AssertEqual(true, bothIntact.WillHarvestNaturalKidney, "Both intact harvests chosen kidney");

        KidneySurgeryDecision missingSlot = KidneySurgeryRules.EvaluateDualTankSurgery(false, true, KidneySide.Left, false);
        AssertEqual(true, missingSlot.Allowed, "Missing target kidney slot allowed");
        AssertEqual(false, missingSlot.WillHarvestNaturalKidney, "Missing target does not harvest");

        KidneySurgeryDecision lastKidney = KidneySurgeryRules.EvaluateDualTankSurgery(false, true, KidneySide.Right, false);
        AssertEqual(false, lastKidney.Allowed, "Removing last remaining kidney blocked");

        KidneySurgeryDecision duplicate = KidneySurgeryRules.EvaluateDualTankSurgery(true, true, KidneySide.Right, true);
        AssertEqual(false, duplicate.Allowed, "Duplicate Dual Tank blocked");
    }

    private static void TestTankAttachmentLogic()
    {
        TankSettingsModel settings = new();

        AssertEqual(false, TankAttachmentLogic.CanInstallAttachment(hasTank: false, alreadyHasAttachment: false), "Requires base tank");
        AssertEqual(false, TankAttachmentLogic.CanInstallAttachment(hasTank: true, alreadyHasAttachment: true), "Blocks duplicate attachment");
        AssertEqual(true, TankAttachmentLogic.CanInstallAttachment(hasTank: true, alreadyHasAttachment: false), "Allows valid attachment");

        AssertEqual(true, TankAttachmentLogic.ShouldAutoFeed(true, 0.25f, 0.30f, false), "Triggers below threshold");
        AssertEqual(false, TankAttachmentLogic.ShouldAutoFeed(true, 0.50f, 0.30f, false), "Skips above threshold");
        AssertEqual(false, TankAttachmentLogic.ShouldAutoFeed(true, 0.10f, 0.30f, true), "Skips dead pawn");
        AssertEqual(false, TankAttachmentLogic.ShouldAutoFeed(true, 0.10f, 0.30f, false, isFoodFrozen: true), "Skips frozen food need (deathrest)");
        AssertNear(0.65f, TankAttachmentLogic.ComputeAutoFeedNutritionWanted(0.35f, 1.0f), 0.001f, "Wanted nutrition");

        // Auto-Feed item eligibility: allows Paste/Milk, blocks Beer/drugs, blocks Hemogen for non-hemogenic
        AssertEqual(true, TankAttachmentLogic.IsEligibleForAutoFeedFood(true, false, false, false, 0.9f, true), "Allows Nutrient Paste");
        AssertEqual(false, TankAttachmentLogic.IsEligibleForAutoFeedFood(true, true, true, false, 0.08f, true), "Blocks Beer / drugs");
        AssertEqual(false, TankAttachmentLogic.IsEligibleForAutoFeedFood(true, false, false, true, 0.1f, true), "Blocks HemogenPack as food");
        AssertEqual(false, TankAttachmentLogic.IsEligibleForAutoFeedFood(true, false, false, false, 0.9f, false), "Respects FoodUtility.WillEat");
        AssertEqual(true, TankAttachmentLogic.IsEligibleForAutoFeedHemogen(true, true, true, true, true), "Allows HemogenPack for hemogenic pawn");
        AssertEqual(false, TankAttachmentLogic.IsEligibleForAutoFeedHemogen(true, true, false, true, true), "Blocks HemogenPack for non-hemogenic pawn");

        // Spoilage suppression: Refrigeration suppresses all; Fermentation suppresses Wort so it doesn't rot at Day 5 before Day 6 completion
        AssertEqual(true, TankAttachmentLogic.ShouldSuppressChamberSpoilage(true, false, false), "Refrigeration suppresses spoilage");
        AssertEqual(true, TankAttachmentLogic.ShouldSuppressChamberSpoilage(false, true, true), "Fermentation suppresses Wort spoilage");
        AssertEqual(false, TankAttachmentLogic.ShouldSuppressChamberSpoilage(false, true, false), "Fermentation does not refrigerate Milk/Paste");
        AssertEqual(false, TankAttachmentLogic.ShouldSuppressChamberSpoilage(false, false, true), "Unrefrigerated/unfermented Wort rots normally");

        // Fermentation progress dilution on partial Wort additions
        AssertNear(0.25f, TankAttachmentLogic.DiluteFermentationProgress(0.50f, 10, 10), 0.001f, "Adding equal fresh Wort halves progress");

        AssertNear(0f, TankAttachmentLogic.ComputeRefrigeratedComfyTempShift(settings, false), 0.001f, "No temp shift without fridge");
        AssertNear(9f, TankAttachmentLogic.ComputeRefrigeratedComfyTempShift(settings, true), 0.001f, "Fridge +9C temp shift");

        // Halfway through 6-day fermentation (3 days = 180,000 ticks)
        FermentationStepResult mid = TankAttachmentLogic.AdvanceFermentation(0f, 180000, 6f, true, true);
        AssertEqual(false, mid.Completed, "Not completed at 3/6 days");
        AssertNear(0.50f, mid.NewProgress, 0.001f, "50% fermentation progress");

        // Remaining 3 days completes fermentation and resets progress
        FermentationStepResult done = TankAttachmentLogic.AdvanceFermentation(mid.NewProgress, 180000, 6f, true, true);
        AssertEqual(true, done.Completed, "Completed at 6/6 days");
        AssertNear(0f, done.NewProgress, 0.001f, "Resets progress on completion");

        // Emptying wort resets fermentation progress
        FermentationStepResult empty = TankAttachmentLogic.AdvanceFermentation(0.50f, 250, 6f, true, false);
        AssertEqual(false, empty.Completed, "Empty tank does not complete");
        AssertNear(0f, empty.NewProgress, 0.001f, "Empty tank resets progress");
    }

    private static void TestLiquidFilterRules()
    {
        AssertEqual(true, LiquidFilterRules.IsStorableLiquid("Chemfuel", "chemfuel", true, false, false, false), "Built-in Chemfuel");
        AssertEqual(true, LiquidFilterRules.IsStorableLiquid("Milk", "milk", true, false, false, false), "Built-in Milk");
        AssertEqual(true, LiquidFilterRules.IsStorableLiquid("MealNutrientPaste", "nutrient paste meal", true, false, false, false), "Built-in Nutrient Paste");
        AssertEqual(true, LiquidFilterRules.IsStorableLiquid("Beer", "beer", true, false, true, true), "Built-in Beer (ingestible bottle)");
        AssertEqual(true, LiquidFilterRules.IsStorableLiquid("HemogenPack", "hemogen pack", true, false, false, false), "Built-in Hemogen");
        AssertEqual(true, LiquidFilterRules.IsStorableLiquid("Mod_BerryJuice", "berry juice", true, false, true, false), "Modded fluid food");
        AssertEqual(true, LiquidFilterRules.IsStorableLiquid("Mod_ColdBrew", "cold brew coffee", true, false, false, true), "Modded drink sound");
        AssertEqual(false, LiquidFilterRules.IsStorableLiquid("Steel", "steel", true, false, false, false), "Rejects Steel");
        AssertEqual(false, LiquidFilterRules.IsStorableLiquid("Gun_MilkBlaster", "milk blaster", true, true, false, false), "Rejects non-ingestible weapons");
        AssertEqual(false, LiquidFilterRules.IsStorableLiquid("Leather_Thrumbo", "thrumbofur", true, false, false, false), "Rejects Thrumbofur substring false positive");
        AssertEqual(false, LiquidFilterRules.IsStorableLiquid("MechSerumHealer", "healer mech serum", true, false, false, false), "Rejects MechSerum substring false positive");
        AssertEqual(false, LiquidFilterRules.IsStorableLiquid("UnfinishedMusicalInstrument", "unfinished musical instrument", false, false, false, false), "Rejects non-storable unfinished items");

        AssertEqual(false, LiquidFilterRules.CanPullFromRefrigeratedPipeNet(false, null, false), "Unrefrigerated tank blocks passive refrigerated pull by default");
        AssertEqual(true, LiquidFilterRules.CanPullFromRefrigeratedPipeNet(true, null, false), "Refrigerated tank allows passive pull by default");
        AssertEqual(false, LiquidFilterRules.CanPullFromRefrigeratedPipeNet(true, false, false), "Refrigerated tank respects explicit OFF override");
        AssertEqual(true, LiquidFilterRules.CanPullFromRefrigeratedPipeNet(false, true, false), "Unrefrigerated tank respects explicit ON override");
        AssertEqual(true, LiquidFilterRules.CanPullFromRefrigeratedPipeNet(false, false, true), "On-demand immediate dispense allows pull");
    }

    private static void TestBulkHaulPlanner()
    {
        AssertEqual(false, BulkHaulPlanner.ShouldInterceptDirectCapture(true, isIngestJob: true, true, 10f), "Never intercepts eating");
        AssertEqual(true, BulkHaulPlanner.ShouldInterceptDirectCapture(true, isIngestJob: false, true, 10f), "Captures allowed liquid");
        AssertEqual(false, BulkHaulPlanner.ShouldInterceptDirectCapture(true, isIngestJob: false, true, 0f), "Skips when full");

        int floorTicks = BulkHaulPlanner.ComputeTransferDurationTicks(10f, isPlumbingSourceOrDest: false);
        int pipeTicks = BulkHaulPlanner.ComputeTransferDurationTicks(10f, isPlumbingSourceOrDest: true);
        AssertEqual(true, pipeTicks < floorTicks, "Plumbing transfer faster than floor transfer");

        int fastRefuel = BulkHaulPlanner.ComputeRefuelDurationTicks(240, 1.75f);
        AssertEqual(true, fastRefuel < 240 && fastRefuel >= 15, "Refuel from tank faster than vanilla");

        // 10L remaining, three Chemfuel stacks (7.5L each): picks two nearest to fill capacity
        List<HaulSourceCandidate> candidates =
        [
            new(0, 100f, 0.05f, 150),
            new(1, 9f, 0.05f, 150),
            new(2, 25f, 0.05f, 150)
        ];
        List<int> picked = BulkHaulPlanner.PlanBulkHaulIndices(10f, candidates);
        AssertEqual(2, picked.Count, "Picks 2 stacks to fill 10L");
        AssertEqual(1, picked[0], "Nearest stack first");
        AssertEqual(2, picked[1], "Second nearest stack next");
    }

    private static void TestLivingVatRules()
    {
        AssertEqual(true, LivingVatRules.CanEmergencyVent(true, false, true, true), "Alive spawned pawn with liquid can vent");
        AssertEqual(false, LivingVatRules.CanEmergencyVent(true, false, false, true), "Despawned pawn cannot vent");
        AssertEqual(false, LivingVatRules.CanEmergencyVent(true, false, true, false), "Empty tank cannot vent");
        AssertEqual(false, LivingVatRules.CanEmergencyVent(true, true, true, true), "Dead pawn cannot vent");
        AssertEqual(false, LivingVatRules.CanEmergencyVent(false, false, true, true), "Uncontrolled/hostile pawn cannot vent");

        AssertEqual(true, LivingVatRules.CanDrawFromLivingVat(false, true, false, false, false, 2, 4), "Higher priority destination draws from stationary vat");
        AssertEqual(false, LivingVatRules.CanDrawFromLivingVat(false, false, false, false, false, 2, 4), "Tankless pawn cannot be drawn from");
        AssertEqual(false, LivingVatRules.CanDrawFromLivingVat(false, true, true, false, false, 2, 4), "Dead pawn cannot be drawn from");
        AssertEqual(false, LivingVatRules.CanDrawFromLivingVat(true, true, false, false, false, 2, 4), "Pawn cannot draw from itself");
        AssertEqual(false, LivingVatRules.CanDrawFromLivingVat(false, true, false, false, true, 2, 4), "Skips actively moving tanker");
        AssertEqual(false, LivingVatRules.CanDrawFromLivingVat(false, true, false, true, false, 2, 4), "Skips hostile tanker");
        AssertEqual(false, LivingVatRules.CanDrawFromLivingVat(false, true, false, false, false, 3, 3), "Equal priority blocked to prevent thrashing");
        AssertEqual(false, LivingVatRules.CanDrawFromLivingVat(false, true, false, false, false, 4, 2), "Lower priority blocked to prevent thrashing");
        AssertEqual(false, LivingVatRules.CanDrawFromLivingVat(false, true, false, false, false, 0, 1, sampleIsRotten: true, sourceIsDowned: false), "Other pawns do not siphon rotten liquid from a mobile tanker");
        AssertEqual(true, LivingVatRules.CanDrawFromLivingVat(false, true, false, false, false, 0, 1, sampleIsRotten: true, sourceIsDowned: true), "Colonists can drain rotten liquid from a downed living vat");
    }

    private static void TestChemfuelExplosion()
    {
        TankSettingsModel settings = new();

        AssertEqual(true, ChemfuelExplosionCalculator.ShouldDetonateOnHit(true, 50, true, true, false, false), "Bullet to stomach with chemfuel detonates");
        AssertEqual(true, ChemfuelExplosionCalculator.ShouldDetonateOnHit(true, 50, true, false, true, true), "Bullet to Dual Tank kidney slot detonates");
        AssertEqual(false, ChemfuelExplosionCalculator.ShouldDetonateOnHit(true, 50, true, false, false, true), "Non-dual tank kidney hit does not detonate");
        AssertEqual(false, ChemfuelExplosionCalculator.ShouldDetonateOnHit(true, 0, true, true, false, false), "Empty chemfuel tank does not detonate");
        AssertEqual(false, ChemfuelExplosionCalculator.ShouldDetonateOnHit(true, 50, false, true, false, false), "Non-projectile hit does not detonate");

        ChemfuelExplosionSpec stack150 = ChemfuelExplosionCalculator.ComputeExplosion(settings, 150, hasCompressionValve: false);
        ChemfuelExplosionSpec basic200 = ChemfuelExplosionCalculator.ComputeExplosion(settings, 200, hasCompressionValve: false);
        ChemfuelExplosionSpec dual400 = ChemfuelExplosionCalculator.ComputeExplosion(settings, 400, hasCompressionValve: false);
        ChemfuelExplosionSpec compressed200 = ChemfuelExplosionCalculator.ComputeExplosion(settings, 200, hasCompressionValve: true);
        ChemfuelExplosionSpec capped = ChemfuelExplosionCalculator.ComputeExplosion(settings, 5000, hasCompressionValve: true);

        // Vanilla 150-unit CompExplosive parity: 1.1 + Sqrt(149 * 0.037) ~= 3.448
        AssertNear(3.448f, stack150.FireRadius, 0.02f, "Vanilla 150-unit sqrt radius parity");
        AssertEqual(true, dual400.FireRadius > basic200.FireRadius && dual400.FireDamage > basic200.FireDamage, "200 -> 400 chemfuel scales uncapped");
        AssertEqual(true, compressed200.FireRadius > basic200.FireRadius && compressed200.FireDamage > basic200.FireDamage, "Compression Valve amplifies 200-unit blast");
        AssertNear(settings.ChemfuelExplosionMaxRadius, capped.FireRadius, 0.001f, "Extreme chemfuel respects max cap");
        AssertNear(basic200.FireRadius + settings.BoneShrapnelExtraRadius, basic200.ShrapnelRadius, 0.001f, "Bone shrapnel flies further than fireball");
    }

    private static void TestTankerWorkPriorityRules()
    {
        // Player work priority: 1 is higher than 2; 0 is disabled
        AssertEqual(true, TankerWorkPriorityRules.TankerHasEqualOrHigherPriority(2, 1), "Priority 1 beats 2");
        AssertEqual(true, TankerWorkPriorityRules.TankerHasEqualOrHigherPriority(2, 2), "Equal priority 2 matches 2");
        AssertEqual(false, TankerWorkPriorityRules.TankerHasEqualOrHigherPriority(1, 2), "Lower tanker priority 2 does not beat 1");
        AssertEqual(false, TankerWorkPriorityRules.TankerHasEqualOrHigherPriority(2, 0), "Disabled tanker never preempts");

        AssertEqual(true, TankerWorkPriorityRules.ShouldDeferToMatchedTanker(false, false, 2, true, 2, 400f, 2025f, false), "Defers to nearby equal-priority tanker");
        AssertEqual(false, TankerWorkPriorityRules.ShouldDeferToMatchedTanker(true, false, 2, true, 1, 100f, 2025f, false), "Forced orders never defer");
        AssertEqual(false, TankerWorkPriorityRules.ShouldDeferToMatchedTanker(false, true, 2, true, 1, 100f, 2025f, false), "Matched tanker never defers");
        AssertEqual(false, TankerWorkPriorityRules.ShouldDeferToMatchedTanker(false, false, 2, true, 2, 5000f, 2025f, false), "Far tanker outside radius does not defer");
        AssertEqual(false, TankerWorkPriorityRules.ShouldDeferToMatchedTanker(false, false, 2, true, 1, 100f, 2025f, true), "Starvation grace window prevents deferral");

        TankerDeferralTracker tracker = new(deferralWindowTicks: 120, starvationGraceTicks: 300);
        AssertEqual(false, tracker.IsInStarvationGraceWindow(1, 42, 1000), "Not in grace before first deferral");
        tracker.RecordDeferral(1, 42, 1000);
        tracker.RecordDeferral(2, 42, 1050); // Different map does not wipe map 1
        AssertEqual(false, tracker.IsInStarvationGraceWindow(1, 42, 1119), "Tick 119 still in deferral window");
        AssertEqual(true, tracker.IsInStarvationGraceWindow(1, 42, 1120), "Exact boundary tick 120 enters grace");
        AssertEqual(false, tracker.IsInStarvationGraceWindow(2, 42, 1120), "Map 2 isolated from map 1 grace");
        AssertEqual(false, tracker.IsInStarvationGraceWindow(1, 42, 1420), "Exact expiry tick 420 clears grace");
        AssertEqual(false, tracker.IsInStarvationGraceWindow(2, 42, 900), "Clock rewind clears stale entry");
    }

    private static void TestPrisonerTankWorkRules()
    {
        AssertEqual(true, PrisonerTankWorkRules.CanPrisonerDoTankWork(true, true, false, true, false, false, false, false, false, true, true), "Healthy awake prisoner tanker on home map works");
        AssertEqual(false, PrisonerTankWorkRules.CanPrisonerDoTankWork(false, true, false, true, false, false, false, false, false, true, true), "Non-prisoner excluded");
        AssertEqual(false, PrisonerTankWorkRules.CanPrisonerDoTankWork(true, false, false, true, false, false, false, false, false, true, true), "Non-home-map prisoner excluded so escape works");
        AssertEqual(false, PrisonerTankWorkRules.CanPrisonerDoTankWork(true, true, true, true, false, false, false, false, false, true, true), "Released prisoner excluded");
        AssertEqual(false, PrisonerTankWorkRules.CanPrisonerDoTankWork(true, true, false, false, false, false, false, false, false, true, true), "Tankless prisoner excluded");
        AssertEqual(false, PrisonerTankWorkRules.CanPrisonerDoTankWork(true, true, false, true, true, false, false, false, false, true, true), "Dead prisoner excluded");
        AssertEqual(false, PrisonerTankWorkRules.CanPrisonerDoTankWork(true, true, false, true, false, true, false, false, false, true, true), "Downed prisoner excluded");
        AssertEqual(false, PrisonerTankWorkRules.CanPrisonerDoTankWork(true, true, false, true, false, false, true, false, false, true, true), "Mental-state prisoner excluded");
        AssertEqual(false, PrisonerTankWorkRules.CanPrisonerDoTankWork(true, true, false, true, false, false, false, true, false, true, true), "Prison-breaking prisoner excluded");
        AssertEqual(false, PrisonerTankWorkRules.CanPrisonerDoTankWork(true, true, false, true, false, false, false, false, true, true, true), "Medical-rest prisoner excluded");
        AssertEqual(false, PrisonerTankWorkRules.CanPrisonerDoTankWork(true, true, false, true, false, false, false, false, false, false, true), "Sleeping prisoner excluded");
        AssertEqual(false, PrisonerTankWorkRules.CanPrisonerDoTankWork(true, true, false, true, false, false, false, false, false, true, false), "No manipulation excluded");

        // Prison Expanded regime & sector gating (unmanaged vs painted prison Work-only, confinement, penal squad, bitmask)
        AssertEqual(true, PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(isManagedPrisoner: false, isConfined: false, (int)PrisonExpandedRegimePhase.Lockup, isPenalActive: false), "Unmanaged vanilla prisoner unaffected by PE phases");
        AssertEqual(false, PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(isManagedPrisoner: false, isConfined: true, (int)PrisonExpandedRegimePhase.Work, isPenalActive: false), "Unmanaged prisoner in solitary confinement excluded");
        AssertEqual(false, PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(isManagedPrisoner: false, isConfined: false, (int)PrisonExpandedRegimePhase.Work, isPenalActive: true), "Active penal-squad prisoner excluded");
        AssertEqual(true, PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(isManagedPrisoner: true, isConfined: false, (int)PrisonExpandedRegimePhase.Work, isPenalActive: false), "Managed prisoner works during Work phase");
        AssertEqual(false, PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(isManagedPrisoner: true, isConfined: false, (int)PrisonExpandedRegimePhase.Free, isPenalActive: false), "Managed prisoner defers during Free phase so PE Joy/recreation runs");
        AssertEqual(false, PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(isManagedPrisoner: true, isConfined: true, (int)PrisonExpandedRegimePhase.Work, isPenalActive: false), "Solitary/confined prisoner blocked even during Work phase");
        AssertEqual(false, PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(isManagedPrisoner: true, isConfined: false, (int)PrisonExpandedRegimePhase.Lockup, isPenalActive: false), "Managed prisoner blocked during Lockup");
        AssertEqual(false, PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(isManagedPrisoner: true, isConfined: false, (int)PrisonExpandedRegimePhase.Sleep, isPenalActive: false), "Managed prisoner blocked during Sleep");
        AssertEqual(false, PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(isManagedPrisoner: true, isConfined: false, (int)PrisonExpandedRegimePhase.Eat, isPenalActive: false), "Managed prisoner defers during scheduled Eat phase");
        AssertEqual(false, PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(isManagedPrisoner: true, isConfined: false, (int)PrisonExpandedRegimePhase.Yard, isPenalActive: false), "Managed prisoner defers during Yard phase");
        AssertEqual(false, PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(isManagedPrisoner: true, isConfined: false, (int)PrisonExpandedRegimePhase.Wash, isPenalActive: false), "Managed prisoner defers during Wash phase");

        // Prison Expanded sector bitmask (Shared=1, Low=3 -> mask = (1<<1)|(1<<3) = 0b00001010)
        byte lowTierMask = (byte)((1 << 1) | (1 << 3));
        AssertEqual(false, PrisonerTankWorkRules.IsSectorAllowed(0, lowTierMask), "Outside prison (None=0) rejected for managed prisoner");
        AssertEqual(true, PrisonerTankWorkRules.IsSectorAllowed(1, lowTierMask), "Shared sector (1) allowed");
        AssertEqual(true, PrisonerTankWorkRules.IsSectorAllowed(3, lowTierMask), "Home Low sector (3) allowed");
        AssertEqual(false, PrisonerTankWorkRules.IsSectorAllowed(5, lowTierMask), "High-security sector (5) rejected for Low-tier prisoner");
        AssertEqual(false, PrisonerTankWorkRules.IsSectorAllowed(-1, lowTierMask), "Negative sector index rejected");
        AssertEqual(false, PrisonerTankWorkRules.IsSectorAllowed(8, lowTierMask), "Out-of-range sector index rejected");
    }

    private static void TestPipeNetTransferRules()
    {
        AssertEqual(true, PipeNetTransferRules.IsExcludedPumpBackBuilding("VNPE_NutrientPasteFeeder"), "Excludes VENP Feeder");
        AssertEqual(false, PipeNetTransferRules.IsExcludedPumpBackBuilding("VNPE_NutrientPasteDripper"), "Allows VENP Dripper");

        AssertEqual(true, PipeNetTransferRules.IsValidPipeAccessBuilding("VNPE_NutrientPasteDripper"), "Dripper is valid access");
        AssertEqual(true, PipeNetTransferRules.IsValidPipeAccessBuilding("VNPE_NutrientPasteTap"), "Tap is valid access");
        AssertEqual(true, PipeNetTransferRules.IsValidPipeAccessBuilding("VNPE_NutrientPasteVat", hasResourceStorageComp: true), "Vat is valid access");
        AssertEqual(false, PipeNetTransferRules.IsValidPipeAccessBuilding("GrowthVat"), "Excludes Biotech GrowthVat");
        AssertEqual(false, PipeNetTransferRules.IsValidPipeAccessBuilding("BiosculpterPod"), "Excludes Ideology BiosculpterPod");
        AssertEqual(false, PipeNetTransferRules.IsValidPipeAccessBuilding("VNPE_NutrientPastePipe"), "Excludes bare pipe");
        AssertEqual(false, PipeNetTransferRules.IsValidPipeAccessBuilding("VNPE_NutrientPasteGrinder"), "Excludes Grinder");

        // Unrefrigerated tank blocked from passively pulling from refrigerated VENP net (prevents Grinder spoilage)
        PipeTransferDecision blockedUnfridge = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: true,
            tankHasRefrigeration: false, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 0, tankCanAddUnitsOfNetFluid: 20,
            netLiveStored: 50f, netAvailableCapacity: 25f, tankFillPriority: 4);
        AssertEqual(PipeTransferDirection.None, blockedUnfridge.Direction, "Unrefrigerated tank cannot passively pull from refrigerated VENP net");

        // Refrigerated tank allowed to pull when tank fill priority > net implicit priority (2)
        PipeTransferDecision allowedFridge = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: true,
            tankHasRefrigeration: true, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 0, tankCanAddUnitsOfNetFluid: 20,
            netLiveStored: 50f, netAvailableCapacity: 25f, tankFillPriority: 3);
        AssertEqual(PipeTransferDirection.FillFromNet, allowedFridge.Direction, "Refrigerated tank fills from net");
        AssertEqual(20, allowedFridge.UnitsToTransfer, "Transfers up to tank capacity");

        // Dual Tank split-priority: 1 extractable unit in Chamber A (< minTransferUnits) does NOT block filling high-priority Chamber B
        PipeTransferDecision dualSplitFill = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: true,
            tankHasRefrigeration: true, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 1, tankCanAddUnitsOfNetFluid: 15,
            netLiveStored: 50f, netAvailableCapacity: 25f, tankFillPriority: 4);
        AssertEqual(PipeTransferDirection.FillFromNet, dualSplitFill.Direction, "1 extractable unit in A does not block filling B");

        // Tank with lower priority pumps paste back into Dripper/Tap/Vat (but NOT into Feeder)
        PipeTransferDecision pumpDripper = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: true,
            tankHasRefrigeration: false, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 15, tankCanAddUnitsOfNetFluid: 5,
            netLiveStored: 10f, netAvailableCapacity: 40f, tankFillPriority: 1);
        AssertEqual(PipeTransferDirection.PumpIntoNet, pumpDripper.Direction, "Lower-priority tank pumps into Dripper");
        AssertEqual(15, pumpDripper.UnitsToTransfer, "Pumps all 15 stored units");

        PipeTransferDecision blockedFeeder = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: true, isRefrigeratedNet: true,
            tankHasRefrigeration: false, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 15, tankCanAddUnitsOfNetFluid: 5,
            netLiveStored: 10f, netAvailableCapacity: 40f, tankFillPriority: 1);
        AssertEqual(PipeTransferDirection.None, blockedFeeder.Direction, "Blocks pump-back into VENP Feeder");

        // Non-finite net values safely yield None
        PipeTransferDecision nonFinite = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: false,
            tankHasRefrigeration: true, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: true,
            tankExtractableUnitsForNet: 10, tankCanAddUnitsOfNetFluid: 10,
            netLiveStored: float.NaN, netAvailableCapacity: float.PositiveInfinity, tankFillPriority: 4);
        AssertEqual(PipeTransferDirection.None, nonFinite.Direction, "Non-finite net values do not trigger transfer");

        // Cooldown blocks passive transfer, but explicit forced right-click bypasses cooldown
        PipeTransferDecision blockedCooldown = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: true, isExcludedPumpBackTarget: false, isRefrigeratedNet: false,
            tankHasRefrigeration: true, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 10, tankCanAddUnitsOfNetFluid: 10,
            netLiveStored: 20f, netAvailableCapacity: 20f, tankFillPriority: 4);
        AssertEqual(PipeTransferDirection.None, blockedCooldown.Direction, "Cooldown blocks passive transfer");

        PipeTransferDecision forcedCooldown = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: true, isExcludedPumpBackTarget: false, isRefrigeratedNet: false,
            tankHasRefrigeration: true, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 0, tankCanAddUnitsOfNetFluid: 10,
            netLiveStored: 20f, netAvailableCapacity: 20f, tankFillPriority: 2,
            isForced: true, tankTotalStoredUnitsOfNetFluid: 0);
        AssertEqual(PipeTransferDirection.FillFromNet, forcedCooldown.Direction, "Forced transfer bypasses cooldown and equal-priority tie when tank empty");
        AssertEqual(10, forcedCooldown.UnitsToTransfer, "Forced fill transfers up to capacity");

        // Equal priority (default Normal == Normal): passive yields None; forced pumps stored fluid or fills when empty/Feeder/net full
        PipeTransferDecision passiveEqualTie = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: true,
            tankHasRefrigeration: true, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 0, tankCanAddUnitsOfNetFluid: 10,
            netLiveStored: 20f, netAvailableCapacity: 20f, tankFillPriority: 2);
        AssertEqual(PipeTransferDirection.None, passiveEqualTie.Direction, "Passive equal priority yields None to prevent thrashing");

        PipeTransferDecision forcedEqualPump = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: true,
            tankHasRefrigeration: false, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 0, tankCanAddUnitsOfNetFluid: 10,
            netLiveStored: 20f, netAvailableCapacity: 20f, tankFillPriority: 2,
            isForced: true, tankTotalStoredUnitsOfNetFluid: 6);
        AssertEqual(PipeTransferDirection.PumpIntoNet, forcedEqualPump.Direction, "Forced equal-priority tank with stored fluid pumps into net");
        AssertEqual(6, forcedEqualPump.UnitsToTransfer, "Forced equal-priority pump transfers all 6 stored units");

        PipeTransferDecision forcedEqualFeederFill = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: true, isRefrigeratedNet: true,
            tankHasRefrigeration: false, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 0, tankCanAddUnitsOfNetFluid: 10,
            netLiveStored: 20f, netAvailableCapacity: 20f, tankFillPriority: 2,
            isForced: true, tankTotalStoredUnitsOfNetFluid: 6);
        AssertEqual(PipeTransferDirection.FillFromNet, forcedEqualFeederFill.Direction, "Forced click on excluded Feeder falls through to FillFromNet");

        // Forced high-priority tank with partial stock fills remaining space; when full, forced click falls back to pumping into net
        PipeTransferDecision forcedHighPartialFill = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: true,
            tankHasRefrigeration: false, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 0, tankCanAddUnitsOfNetFluid: 10,
            netLiveStored: 20f, netAvailableCapacity: 20f, tankFillPriority: 3,
            isForced: true, tankTotalStoredUnitsOfNetFluid: 5);
        AssertEqual(PipeTransferDirection.FillFromNet, forcedHighPartialFill.Direction, "Forced higher-priority tank with free space fills instead of draining");

        PipeTransferDecision forcedHighFullPump = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: true,
            tankHasRefrigeration: true, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 0, tankCanAddUnitsOfNetFluid: 0,
            netLiveStored: 20f, netAvailableCapacity: 20f, tankFillPriority: 3,
            isForced: true, tankTotalStoredUnitsOfNetFluid: 15);
        AssertEqual(PipeTransferDirection.PumpIntoNet, forcedHighFullPump.Direction, "Forced full higher-priority tank falls back to pumping into net");

        // Explicit pull override & on-demand higher-priority destination unlock refrigerated PipeNet pull for unrefrigerated tank
        PipeTransferDecision overridePull = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: true,
            tankHasRefrigeration: false, tankAllowPullOverride: true, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 0, tankCanAddUnitsOfNetFluid: 12,
            netLiveStored: 30f, netAvailableCapacity: 10f, tankFillPriority: 3);
        AssertEqual(PipeTransferDirection.FillFromNet, overridePull.Direction, "Explicit tankAllowPullOverride allows refrigerated pull");

        PipeTransferDecision overrideBlockedFridge = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: true,
            tankHasRefrigeration: true, tankAllowPullOverride: false, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 0, tankCanAddUnitsOfNetFluid: 12,
            netLiveStored: 30f, netAvailableCapacity: 10f, tankFillPriority: 4);
        AssertEqual(PipeTransferDirection.None, overrideBlockedFridge.Direction, "Explicit false override blocks even refrigerated tank from passive pull");

        PipeTransferDecision onDemandPull = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: true,
            tankHasRefrigeration: false, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: true,
            tankExtractableUnitsForNet: 0, tankCanAddUnitsOfNetFluid: 12,
            netLiveStored: 30f, netAvailableCapacity: 10f, tankFillPriority: 2,
            immediateDestinationFreeUnits: 5);
        AssertEqual(PipeTransferDirection.FillFromNet, onDemandPull.Direction, "On-demand higher-priority destination unlocks refrigerated pull at Normal tank priority");
        AssertEqual(5, onDemandPull.UnitsToTransfer, "On-demand refrigerated pull is capped to actual immediate destination free space");

        PipeTransferDecision onDemandBelowMin = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: true,
            tankHasRefrigeration: false, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: true,
            tankExtractableUnitsForNet: 0, tankCanAddUnitsOfNetFluid: 12,
            netLiveStored: 30f, netAvailableCapacity: 10f, tankFillPriority: 2,
            immediateDestinationFreeUnits: 1);
        AssertEqual(PipeTransferDirection.None, onDemandBelowMin.Direction, "On-demand destination with space below minTransferUnits does not trigger pull");

        PipeTransferDecision passiveIgnoresOnDemandCap = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: true,
            tankHasRefrigeration: true, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 0, tankCanAddUnitsOfNetFluid: 12,
            netLiveStored: 30f, netAvailableCapacity: 10f, tankFillPriority: 3,
            immediateDestinationFreeUnits: 0);
        AssertEqual(PipeTransferDirection.FillFromNet, passiveIgnoresOnDemandCap.Direction, "Independently authorized refrigerated tank fills even with 0 immediate destination space");
        AssertEqual(12, passiveIgnoresOnDemandCap.UnitsToTransfer, "Independently authorized refrigerated tank fills full tank capacity");

        // Full-net and Feeder split-priority: when pump-back is impossible, Dual Tank still fills high-priority chamber B
        PipeTransferDecision fullNetSplitFill = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: false, isRefrigeratedNet: true,
            tankHasRefrigeration: true, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 10, tankCanAddUnitsOfNetFluid: 12,
            netLiveStored: 100f, netAvailableCapacity: 0f, tankFillPriority: 4);
        AssertEqual(PipeTransferDirection.FillFromNet, fullNetSplitFill.Direction, "Full net falls through to filling high-priority chamber B");

        PipeTransferDecision feederSplitFill = PipeNetTransferRules.PlanTransfer(
            isCoolingDown: false, isExcludedPumpBackTarget: true, isRefrigeratedNet: true,
            tankHasRefrigeration: true, tankAllowPullOverride: null, hasHigherPriorityImmediateDestination: false,
            tankExtractableUnitsForNet: 10, tankCanAddUnitsOfNetFluid: 12,
            netLiveStored: 100f, netAvailableCapacity: 50f, tankFillPriority: 4);
        AssertEqual(PipeTransferDirection.FillFromNet, feederSplitFill.Direction, "Excluded Feeder falls through to filling high-priority chamber B");

        // Cooldown prevents fill/dispense thrashing
        PipeNetCooldownTracker cooldown = new(900);
        AssertEqual(false, cooldown.IsCoolingDown(1, 99, 1000), "Not cooling down initially");
        cooldown.RecordTransfer(1, 99, 1000);
        AssertEqual(true, cooldown.IsCoolingDown(1, 99, 1500), "Cooling down within 900 ticks");
        AssertEqual(false, cooldown.IsCoolingDown(1, 99, 1900), "Expires at 900 ticks");
    }

    private static void TestEqualMilkingRules()
    {
        AssertEqual(true, EqualMilkingRules.ShouldCaptureEqualMilkingYield(true, isMachineMilking: false, true, 5f), "Hand milking captures into tank");
        AssertEqual(false, EqualMilkingRules.ShouldCaptureEqualMilkingYield(true, isMachineMilking: true, true, 5f), "Piped milking machine is not hijacked");
        AssertEqual(false, EqualMilkingRules.ShouldCaptureEqualMilkingYield(true, isMachineMilking: false, false, 5f), "Disallowed milk not captured");
        AssertEqual(false, EqualMilkingRules.ShouldCaptureEqualMilkingYield(true, isMachineMilking: false, true, 0f), "Full tank lets overflow drop");
        AssertEqual(false, EqualMilkingRules.ShouldCaptureEqualMilkingYield(true, isMachineMilking: false, true, float.NaN), "Non-finite remaining capacity skipped");
        AssertEqual(false, EqualMilkingRules.ShouldCaptureEqualMilkingYield(false, isMachineMilking: false, true, 5f), "Tankless milker skipped");

        string[] emNets = ["Milk", "EM_HumanMilk"];
        AssertEqual(0, EqualMilkingRules.SelectMatchingNetIndex("Milk", emNets), "Selects animal milk net");
        AssertEqual(1, EqualMilkingRules.SelectMatchingNetIndex("EM_HumanMilk", emNets), "Selects human milk net on EM_MilkContainer");
        AssertEqual(-1, EqualMilkingRules.SelectMatchingNetIndex("Chemfuel", emNets), "Rejects unmatched fluid");
        AssertEqual(0, EqualMilkingRules.SelectMatchingNetIndex(null, emNets), "Defaults to first net when unspecified");
        AssertEqual(-1, EqualMilkingRules.SelectMatchingNetIndex("Milk", Array.Empty<string>()), "Empty net list returns -1");

        // Passive pass-through CompResource exclusion on EM taps while keeping bare-CompResource VENP taps/drippers
        AssertEqual(true, EqualMilkingRules.ShouldIncludePipeComp(buildingHasAnyEndpointComp: true, compIsEndpointComp: true), "Includes active tap/storage endpoint comp");
        AssertEqual(false, EqualMilkingRules.ShouldIncludePipeComp(buildingHasAnyEndpointComp: true, compIsEndpointComp: false), "Ignores passive pass-through comp on EM_MilkTap");
        AssertEqual(true, EqualMilkingRules.ShouldIncludePipeComp(buildingHasAnyEndpointComp: false, compIsEndpointComp: false), "Allows bare CompResource on VENP Tap/Dripper");
    }

    private static void TestHoseVisualModel()
    {
        HoseColor chemfuel = HoseVisualModel.GetLiquidColor("Chemfuel");
        HoseColor milk = HoseVisualModel.GetLiquidColor("Milk");
        HoseColor humanMilk = HoseVisualModel.GetLiquidColor("EM_HumanMilk");
        HoseColor paste = HoseVisualModel.GetLiquidColor("MealNutrientPaste");
        HoseColor wort = HoseVisualModel.GetLiquidColor("Wort");
        HoseColor beer = HoseVisualModel.GetLiquidColor("Beer");
        HoseColor hemogen = HoseVisualModel.GetLiquidColor("HemogenPack");
        HoseColor fallback = HoseVisualModel.GetLiquidColor("Mod_UnknownLiquid");
        AssertEqual(true, chemfuel != milk && milk != hemogen && paste != fallback && wort != beer, "Distinct liquid hose colors");
        AssertEqual(milk, humanMilk, "Human milk shares milk tint");

        AssertEqual(true, HoseVisualModel.ShouldRenderHose(true, "HumanTanker_PumpToPipeNet", isInActiveTransferToil: true, pawnIsMoving: false, distanceSquared: 2.0f), "Renders when active toil, stationary, and in reach");
        AssertEqual(false, HoseVisualModel.ShouldRenderHose(false, "HumanTanker_PumpToPipeNet", isInActiveTransferToil: true, pawnIsMoving: false, distanceSquared: 2.0f), "Hidden without tank/vat");
        AssertEqual(false, HoseVisualModel.ShouldRenderHose(true, "HumanTanker_PumpToPipeNet", isInActiveTransferToil: false, pawnIsMoving: false, distanceSquared: 2.0f), "Hidden outside active transfer toil");
        AssertEqual(false, HoseVisualModel.ShouldRenderHose(true, "HumanTanker_PumpToPipeNet", isInActiveTransferToil: true, pawnIsMoving: true, distanceSquared: 2.0f), "Hidden while walking");
        AssertEqual(false, HoseVisualModel.ShouldRenderHose(true, "HumanTanker_PumpToPipeNet", isInActiveTransferToil: true, pawnIsMoving: false, distanceSquared: 25.0f), "Hidden when target out of reach");
        AssertEqual(false, HoseVisualModel.ShouldRenderHose(true, "HumanTanker_PumpToPipeNet", isInActiveTransferToil: true, pawnIsMoving: false, distanceSquared: -1f), "Rejects negative distance");
        AssertEqual(false, HoseVisualModel.ShouldRenderHose(true, "HumanTanker_PumpToPipeNet", isInActiveTransferToil: true, pawnIsMoving: false, distanceSquared: float.NaN), "Rejects NaN distance");
        AssertEqual(false, HoseVisualModel.ShouldRenderHose(true, "HaulToCell", isInActiveTransferToil: true, pawnIsMoving: false, distanceSquared: 1.0f), "Hidden on unrelated jobs");

        Point2D p0 = new(0f, 0f);
        Point2D p2 = new(2f, 0f);
        Point2D ctrl = HoseVisualModel.ComputeSagControlPoint(p0, p2, sag: 0.4f);
        Point2D start = HoseVisualModel.EvaluateQuadraticBezier(p0, ctrl, p2, -1f);
        Point2D mid = HoseVisualModel.EvaluateQuadraticBezier(p0, ctrl, p2, 0.5f);
        Point2D end = HoseVisualModel.EvaluateQuadraticBezier(p0, ctrl, p2, 2f);
        AssertNear(0f, start.X, 0.001f, "Clamped t<=0 returns p0");
        AssertNear(1f, mid.X, 0.001f, "Bezier midpoint X");
        AssertEqual(true, mid.Z < 0f, "Bezier midpoint sags downward");
        AssertNear(2f, end.X, 0.001f, "Clamped t>=1 returns p2");
    }

    private static void TestTankJobGuardRules()
    {
        // Living Vat target safety (including drafted combat guard & unconditional hostility rejection)
        AssertEqual(true, TankJobGuardRules.IsVatTargetUsable(true, false, false, false, false, false, true), "Idle colonist/docile prisoner vat usable");
        AssertEqual(false, TankJobGuardRules.IsVatTargetUsable(true, false, isDrafted: true, false, false, false, true), "Drafted tanker vat rejected");
        AssertEqual(false, TankJobGuardRules.IsVatTargetUsable(true, false, false, isHostileToActor: true, false, false, true), "Any hostile vat (including hostile prisoner) rejected");
        AssertEqual(false, TankJobGuardRules.IsVatTargetUsable(true, false, false, false, false, isPrisonBreaking: true, true), "Prison-breaking vat rejected");
        AssertEqual(false, TankJobGuardRules.IsVatTargetUsable(true, false, false, false, isInAggroMentalState: true, false, true), "Berserk vat rejected");

        // Fill target mid-job guard
        AssertEqual(true, TankJobGuardRules.IsFillTargetValidMidJob(true, false, false, false, 1), "Valid fill stack passes");
        AssertEqual(false, TankJobGuardRules.IsFillTargetValidMidJob(true, false, isForbiddenForActor: true, false, 1), "Mid-walk forbidden stack fails");
        AssertEqual(false, TankJobGuardRules.IsFillTargetValidMidJob(true, false, false, isBurning: true, 1), "Burning stack fails");
        AssertEqual(false, TankJobGuardRules.IsFillTargetValidMidJob(true, false, false, false, tankCanAddUnits: 0), "Disallowed/full tank fails");

        // Dispense destination mid-job guard
        AssertEqual(true, TankJobGuardRules.IsDispenseDestinationValidMidJob(true, false, false, true, 5), "Valid dispense destination passes");
        AssertEqual(false, TankJobGuardRules.IsDispenseDestinationValidMidJob(true, isForbiddenForActor: true, false, true, 5), "Forbidden cell fails");
        AssertEqual(false, TankJobGuardRules.IsDispenseDestinationValidMidJob(true, false, hasStaticFire: true, true, 5), "Burning cell fails");
        AssertEqual(false, TankJobGuardRules.IsDispenseDestinationValidMidJob(true, false, false, destinationAcceptsFluid: false, 5), "Filter-changed cell fails");
        AssertEqual(false, TankJobGuardRules.IsDispenseDestinationValidMidJob(true, false, false, true, dispenseUnitsAvailable: 0), "Zero extractable/space fails");

        // Refuel target mid-job guard (matching vanilla JobDriver_Refuel + faction/hostility checks)
        AssertEqual(true, TankJobGuardRules.IsRefuelTargetValidMidJob(true, false, false, false, false, true, false, true, true, true, isAtomicFueling: true, availableTankFuel: 10, fuelNeeded: 10), "Atomic refuel with enough fuel passes");
        AssertEqual(false, TankJobGuardRules.IsRefuelTargetValidMidJob(true, false, false, false, false, true, false, true, true, true, isAtomicFueling: true, availableTankFuel: 9, fuelNeeded: 10), "Atomic refuel with insufficient fuel fails");
        AssertEqual(false, TankJobGuardRules.IsRefuelTargetValidMidJob(true, false, false, isBurning: true, false, true, false, true, true, true, false, 10, 5), "Burning generator fails");
        AssertEqual(false, TankJobGuardRules.IsRefuelTargetValidMidJob(true, false, false, false, isHostileToActor: true, true, false, true, true, true, false, 10, 5), "Hostile building fails");
        AssertEqual(false, TankJobGuardRules.IsRefuelTargetValidMidJob(true, false, false, false, false, matchesExpectedFaction: false, false, true, true, true, false, 10, 5), "Foreign-faction building fails");
        AssertEqual(false, TankJobGuardRules.IsRefuelTargetValidMidJob(true, false, false, false, false, true, false, autoRefuelAllowed: false, true, true, false, 10, 5), "Disabled auto-refuel or flick/deconstruct target fails");
        AssertEqual(false, TankJobGuardRules.IsRefuelTargetValidMidJob(true, false, false, false, false, true, false, true, allowedWhenNotEmpty: false, true, false, 10, 5), "Refuel disallowed when not empty fails");

        // Pipe building mid-job guard
        AssertEqual(true, TankJobGuardRules.IsPipeBuildingValidForActor(true, false, false, false, true, true), "Operational faction pipe building passes");
        AssertEqual(false, TankJobGuardRules.IsPipeBuildingValidForActor(true, false, isForbiddenForActor: true, false, true, true), "Forbidden pipe building fails");
        AssertEqual(false, TankJobGuardRules.IsPipeBuildingValidForActor(true, false, false, isBurning: true, true, true), "Burning pipe building fails");
        AssertEqual(false, TankJobGuardRules.IsPipeBuildingValidForActor(true, false, false, false, isOperational: false, true), "Unpowered/flicked-off pipe building fails");
        AssertEqual(false, TankJobGuardRules.IsPipeBuildingValidForActor(true, false, false, false, true, matchesExpectedFaction: false), "Wrong-faction pipe building fails");
    }

    private static void TestFermentationRegistry()
    {
        FermentationRegistry reg = new();
        AssertEqual(true, reg.IsFermentable("Wort"), "Vanilla Wort seed registered");
        AssertEqual(true, reg.TryGetRecipe("Wort", out FermentationRecipe wortRecipe), "Resolves vanilla Wort recipe");
        AssertEqual("Beer", wortRecipe.OutputDefName, "Vanilla Wort maps to Beer");

        // Vanilla seed cannot be overwritten
        AssertEqual(false, reg.TryRegister(new FermentationRecipe("Wort", "Mod_Ale", 4f, 2f), true, true, true, false, false), "Does not overwrite vanilla Wort seed");

        // Valid modded liquid alcohol recipe (e.g. VBE wine / multi-stage whiskey aging)
        AssertEqual(true, reg.TryRegister(new FermentationRecipe("VBE_Must", "VBE_Wine", 12f, 1f), true, true, true, false, false), "Registers modded wine fermentation");
        AssertEqual(true, reg.TryRegister(new FermentationRecipe("VBE_WhiskeyMash", "VBE_Whiskey", 18f, 0.5f), true, true, true, false, false), "Registers non-1:1 whiskey fermentation");
        AssertEqual(true, reg.TryRegister(new FermentationRecipe("VBE_Whiskey", "VBE_DoubleWhiskey", 24f, 1f), true, true, true, false, false), "Allows valid multi-stage aging chain");
        AssertEqual(false, reg.TryRegister(new FermentationRecipe("VBE_DoubleWhiskey", "VBE_WhiskeyMash", 6f, 1f), true, true, true, false, false), "Rejects multi-step recipe cycle (Mash -> Whiskey -> Double -> Mash)");
        AssertEqual(false, reg.TryRegister(new FermentationRecipe("VBE_Wine", "VBE_Must", 6f, 1f), true, true, true, false, false), "Rejects 2-step recipe cycle (Must -> Wine -> Must)");

        // Rejects solids, non-ingestibles, powered machines, multi-ingredient, and instant crafting
        AssertEqual(false, reg.TryRegister(new FermentationRecipe("Milk", "VCE_Cheese", 6f, 1f), true, outputIsStorableLiquid: false, true, false, false), "Rejects liquid-to-solid cheese aging");
        AssertEqual(false, reg.TryRegister(new FermentationRecipe("RawMeat", "CuredMeat", 6f, 1f), inputIsStorableLiquid: false, outputIsStorableLiquid: false, true, false, false), "Rejects solid meat curing");
        AssertEqual(false, reg.TryRegister(new FermentationRecipe("Chemfuel", "Neutroamine", 2f, 1f), true, true, outputIsIngestible: false, false, false), "Rejects non-ingestible industrial fluid transmutation");
        AssertEqual(false, reg.TryRegister(new FermentationRecipe("Mod_Mash", "Mod_Spirits", 6f, 1f), true, true, true, requiresPower: true, false), "Rejects powered machine processes");
        AssertEqual(false, reg.TryRegister(new FermentationRecipe("Mod_Mash2", "Mod_Spirits2", 6f, 1f), true, true, true, false, isMultiIngredient: true), "Rejects multi-ingredient processes");
        AssertEqual(false, reg.TryRegister(new FermentationRecipe("Mod_Fast", "Mod_Drink", 0.05f, 1f), true, true, true, false, false), "Rejects sub-0.25-day non-fermentation processes");

        // Proportional scaling with configured FermentationDays setting
        AssertEqual(true, reg.TryGetRecipe("VBE_Must", out FermentationRecipe wineRecipe), "Looks up VBE_Must");
        AssertNear(3f, FermentationRegistry.ComputeEffectiveDays(wortRecipe, configuredVanillaDays: 3f), 0.001f, "Vanilla Wort uses configured days");
        AssertNear(6f, FermentationRegistry.ComputeEffectiveDays(wineRecipe, configuredVanillaDays: 3f), 0.001f, "Modded 12-day wine scales proportionally to 6 days at 0.5x setting");

        // Non-1:1 yield ratio math
        AssertEqual(10, FermentationRegistry.ComputeOutputCount(20, 0.5f), "20 mash at 0.5 ratio produces 10 spirits");
        AssertEqual(1, FermentationRegistry.ComputeOutputCount(1, 0.5f), "Single unit batch floors output to 1 rather than destroying batch");
        AssertEqual(0, FermentationRegistry.ComputeOutputCount(0, 1f), "Zero input produces zero output");

        // Modded must/mash/spirit liquid token eligibility without false positives
        AssertEqual(true, LiquidFilterRules.IsStorableLiquid("VBE_Must", "must", true, false, false, false), "VBE_Must recognized as storable liquid");
        AssertEqual(true, LiquidFilterRules.IsStorableLiquid("VBE_WhiskeyMash", "whiskey mash", true, false, false, false), "WhiskeyMash recognized as storable liquid");
        AssertEqual(false, LiquidFilterRules.IsStorableLiquid("Plant_Mustard", "mustard", true, false, false, false), "Whole-token guard prevents mustard false positive");
        AssertEqual(false, LiquidFilterRules.IsStorableLiquid("ShipEngine", "engine", true, false, false, false), "Whole-token guard prevents engine/gin false positive");
    }

    private static void TestCaravanProjectionModel()
    {
        TankSettingsModel settings = new();

        // 1. Empty 10L tanker (80% capacity limit = 8L) packing 200 Chemfuel (0.05L each = 10L): fills 8L (160 units), spills 2L
        CaravanTankerSnapshot chemTanker = new()
        {
            PawnId = 101,
            TotalCapacityLiters = 10f,
            CapacityLimitFraction = 0.80f,
            HasAutoFeed = false,
            HasRefrigeration = false,
            BaseDailyNutritionNeed = 1.6f,
            AcceptsChamberA = def => def == "Chemfuel"
        };
        CaravanLiquidTransferItem chemfuelItem = new("Chemfuel", 0.05f, 0f, 200, false, false, float.PositiveInfinity);
        CaravanProjectionResult chemProj = CaravanProjectionModel.Simulate([chemTanker], [chemfuelItem], settings);

        AssertNear(8f, chemProj.TotalAllocatedLiters, 0.001f, "Allocates up to 80% capacity limit (8L)");
        AssertNear(4f, chemProj.MassSavingsKg, 0.001f, "50% caravan weight factor saves 4kg on 8L packed into tank");
        AssertNear(0.8f, chemProj.ProjectedFillFractionByPawnId[101], 0.001f, "Projects 80% post-fill fraction for speed & carry capacity");

        // Caravan speed multiplier averages over active non-downed humanlikes only (not pack animals/downed pawns)
        float speedFactor = CaravanProjectionModel.ComputeCaravanSpeedFactor(2, [chemProj.ProjectedFillFractionByPawnId[101]], settings);
        float expectedTankSpeed = TankMath.ComputeMoveSpeedFactor(settings, 0.8f);
        AssertNear((1f + expectedTankSpeed) * 0.5f, speedFactor, 0.001f, "Averages projected tanker mobility across active humanlikes");
        float soloSpeedFactor = CaravanProjectionModel.ComputeCaravanSpeedFactor(1, [1.0f], settings);
        AssertNear(TankMath.ComputeMoveSpeedFactor(settings, 1.0f), soloSpeedFactor, 0.001f, "Solo full tanker receives full mobility penalty (not diluted by animals)");

        // 2. Non-AutoFeed tanker NEVER traps edible paste/milk inside tank during caravan packing, and suffers -15% efficiency
        CaravanTankerSnapshot nonAutoFoodTanker = new()
        {
            PawnId = 102,
            TotalCapacityLiters = 10f,
            CapacityLimitFraction = 1f,
            HasAutoFeed = false,
            HasRefrigeration = false,
            BaseDailyNutritionNeed = 1.6f,
            AcceptsChamberA = def => def == "MealNutrientPaste"
        };
        CaravanLiquidTransferItem paste10 = new("MealNutrientPaste", 0.45f, 0.9f, 10, true, true, 0.75f);
        CaravanProjectionResult nonAutoFoodProj = CaravanProjectionModel.Simulate([nonAutoFoodTanker], [paste10], settings);
        AssertNear(0f, nonAutoFoodProj.TotalAllocatedLiters, 0.001f, "Non-AutoFeed tanker does not trap edible paste in tank");
        AssertNear(0f, nonAutoFoodProj.ProjectedFoodRemovedFromSharedNutrition, 0.001f, "Zero edible nutrition removed from shared inventory");

        float nonAutoDays = CaravanProjectionModel.ComputeAdjustedDaysWorthOfFood(
            vanillaDays: 5.625f,
            totalSharedEatersBaseDailyNutrition: 1.6f,
            nonTankerSharedEatersBaseDailyNutrition: 0f,
            tankerStates: nonAutoFoodProj.TankerNutritionStates,
            projectedFoodRemovedFromSharedNutrition: 0f,
            settings: settings);
        AssertNear(5.625f * 0.85f, nonAutoDays, 0.005f, "Non-AutoFeed tanker DaysWorthOfFood reflects -15% feeding penalty");

        // 3. Auto-Feed refrigerated tanker with 10 paste (9.0 nutrition) already in tank and grazing animal (0 shared need) gets 5.625 days
        CaravanTankerSnapshot autoFridge = new()
        {
            PawnId = 202,
            TotalCapacityLiters = 10f,
            CapacityLimitFraction = 1f,
            HasAutoFeed = true,
            HasRefrigeration = true,
            BaseDailyNutritionNeed = 1.6f,
            ChamberALiquidDef = "MealNutrientPaste",
            ChamberALiters = 4.5f,
            ExistingNutritiousBatches = [new TankFoodBatch(9.0f, 0.75f)] // Rot ignored because refrigerated
        };
        CaravanProjectionResult fridgeProj = CaravanProjectionModel.Simulate([autoFridge], Array.Empty<CaravanLiquidTransferItem>(), settings);
        float fridgeDays = CaravanProjectionModel.ComputeAdjustedDaysWorthOfFood(
            vanillaDays: 0f,
            totalSharedEatersBaseDailyNutrition: 1.6f,
            nonTankerSharedEatersBaseDailyNutrition: 0f, // Grazing pack animal contributes 0 shared need
            tankerStates: fridgeProj.TankerNutritionStates,
            projectedFoodRemovedFromSharedNutrition: 0f,
            settings: settings);
        AssertNear(5.625f, fridgeDays, 0.005f, "Refrigerated Auto-Feed tank food counted at full 1.00x with grazing animals excluded");

        // 4. Unrefrigerated Dual Tank with per-chamber rot horizons: 0.75d Paste (5d worth) + 14d Milk (10d worth) = 10.75d usable!
        CaravanTankerSnapshot unfridgeDual = new()
        {
            PawnId = 203,
            TotalCapacityLiters = 20f,
            CapacityLimitFraction = 1f,
            IsDualTank = true,
            HasAutoFeed = true,
            HasRefrigeration = false,
            BaseDailyNutritionNeed = 1.6f,
            ChamberALiquidDef = "MealNutrientPaste",
            ChamberALiters = 4.5f,
            ChamberBLiquidDef = "Milk",
            ChamberBLiters = 9.0f,
            ExistingNutritiousBatches = [new TankFoodBatch(8.0f, 0.75f), new TankFoodBatch(16.0f, 14.0f)]
        };
        CaravanProjectionResult unfridgeDualProj = CaravanProjectionModel.Simulate([unfridgeDual], Array.Empty<CaravanLiquidTransferItem>(), settings);
        float unfridgeDualDays = CaravanProjectionModel.ComputeAdjustedDaysWorthOfFood(
            vanillaDays: 0f,
            totalSharedEatersBaseDailyNutrition: 1.6f,
            nonTankerSharedEatersBaseDailyNutrition: 0f,
            tankerStates: unfridgeDualProj.TankerNutritionStates,
            projectedFoodRemovedFromSharedNutrition: 0f,
            settings: settings);
        AssertNear(10.75f, unfridgeDualDays, 0.01f, "Dual Tank per-chamber rot caps allow 0.75d Paste + 10.0d Milk without collapsing Milk to 0.75d");

        // 5. Companion food protection: 1 Auto-Feed tanker + 1 regular colonist with ONLY 20 Paste (18.0 nut) & 0 backpack meals
        // Tanker takes 10 Paste (9.0 nut) into tank and leaves 10 Paste (9.0 nut) for companion -> BOTH get 5.625 days!
        CaravanTankerSnapshot emptyAutoFridge = new()
        {
            PawnId = 204,
            TotalCapacityLiters = 10f,
            CapacityLimitFraction = 1f,
            HasAutoFeed = true,
            HasRefrigeration = true,
            BaseDailyNutritionNeed = 1.6f,
            AcceptsChamberA = def => def == "MealNutrientPaste"
        };
        CaravanLiquidTransferItem paste20 = new("MealNutrientPaste", 0.45f, 0.9f, 20, true, true, 0.75f);
        CaravanProjectionResult sharedReserveProj = CaravanProjectionModel.Simulate(
            [emptyAutoFridge],
            [paste20],
            settings,
            otherSharedEatersDailyNutrition: 1.6f,
            nonLiquidCaravanFoodNutrition: 0f);
        AssertNear(9.0f, sharedReserveProj.ProjectedFoodRemovedFromSharedNutrition, 0.01f, "Reserves companion's 50% share of paste in backpack");
        float sharedReserveDays = CaravanProjectionModel.ComputeAdjustedDaysWorthOfFood(
            vanillaDays: 5.625f,
            totalSharedEatersBaseDailyNutrition: 3.2f,
            nonTankerSharedEatersBaseDailyNutrition: 1.6f,
            tankerStates: sharedReserveProj.TankerNutritionStates,
            projectedFoodRemovedFromSharedNutrition: sharedReserveProj.ProjectedFoodRemovedFromSharedNutrition,
            settings: settings);
        AssertNear(5.625f, sharedReserveDays, 0.005f, "Both Auto-Feed tanker and companion get 5.625 days without starvation");

        // 5b. Auto-Feed tanker who ALREADY has 10 Paste (9.0 nut) in tank does NOT steal half of companion's 10 Paste
        CaravanTankerSnapshot alreadyFedAutoFridge = new()
        {
            PawnId = 205,
            TotalCapacityLiters = 10f,
            CapacityLimitFraction = 1f,
            HasAutoFeed = true,
            HasRefrigeration = true,
            BaseDailyNutritionNeed = 1.6f,
            ChamberALiquidDef = "MealNutrientPaste",
            ChamberALiters = 4.5f,
            ExistingNutritiousBatches = [new TankFoodBatch(9.0f, float.PositiveInfinity)],
            AcceptsChamberA = def => def == "MealNutrientPaste"
        };
        CaravanProjectionResult alreadyFedProj = CaravanProjectionModel.Simulate(
            [alreadyFedAutoFridge],
            [paste10],
            settings,
            otherSharedEatersDailyNutrition: 1.6f,
            nonLiquidCaravanFoodNutrition: 0f);
        AssertNear(0f, alreadyFedProj.ProjectedFoodRemovedFromSharedNutrition, 0.01f, "Already-stocked Auto-Feed tanker steals 0 of companion's paste");

        // 6. Mixed caravan with 10 Paste + 10 Simple Meals (non-liquid): companion covered by Simple Meals, all 10 Paste go to tank
        CaravanProjectionResult mixedProj = CaravanProjectionModel.Simulate(
            [emptyAutoFridge],
            [paste10],
            settings,
            otherSharedEatersDailyNutrition: 1.6f,
            nonLiquidCaravanFoodNutrition: 9.0f);
        AssertNear(9.0f, mixedProj.ProjectedFoodRemovedFromSharedNutrition, 0.01f, "All 10 Paste allocated to Auto-Feed tank when Simple Meals cover companion");
        float mixedDays = CaravanProjectionModel.ComputeAdjustedDaysWorthOfFood(
            vanillaDays: 5.625f,
            totalSharedEatersBaseDailyNutrition: 3.2f,
            nonTankerSharedEatersBaseDailyNutrition: 1.6f,
            tankerStates: mixedProj.TankerNutritionStates,
            projectedFoodRemovedFromSharedNutrition: mixedProj.ProjectedFoodRemovedFromSharedNutrition,
            settings: settings);
        AssertNear(5.625f, mixedDays, 0.005f, "Mixed caravan with Auto-Feed tank paste + backpack meals yields 5.625 days");

        // 7. Dual Tank allocates two distinct caravan liquids into separate chambers
        CaravanTankerSnapshot dual = new()
        {
            PawnId = 303,
            TotalCapacityLiters = 20f,
            CapacityLimitFraction = 1f,
            IsDualTank = true,
            ChambersLinked = false,
            HasAutoFeed = true,
            AcceptsChamberA = def => def == "Chemfuel",
            AcceptsChamberB = def => def == "Milk"
        };
        CaravanProjectionResult dualProj = CaravanProjectionModel.Simulate(
            [dual],
            [new CaravanLiquidTransferItem("Chemfuel", 0.05f, 0f, 100, false, false, float.PositiveInfinity),
             new CaravanLiquidTransferItem("Milk", 0.045f, 0.05f, 100, true, true, 14f)],
            settings);
        AssertNear(9.5f, dualProj.TotalAllocatedLiters, 0.01f, "Dual Tank allocates both Chemfuel (5L) and Milk (4.5L)");
        AssertNear(0.475f, dualProj.ProjectedFillFractionByPawnId[303], 0.005f, "Dual Tank projects 47.5% combined fill");
    }

    private static void TestDirectTankFeedRules()
    {
        // Standard vs Multi-Feeder external port counts
        AssertEqual(1, DirectTankFeedRules.ComputeMaxExternalFeeders(hasMultiFeeder: false, tankerUsingOwnTankOrWorking: false), "Standard idle tank allows 1 feeder");
        AssertEqual(0, DirectTankFeedRules.ComputeMaxExternalFeeders(hasMultiFeeder: false, tankerUsingOwnTankOrWorking: true), "Standard working tank allows 0 external feeders");
        AssertEqual(3, DirectTankFeedRules.ComputeMaxExternalFeeders(hasMultiFeeder: true, tankerUsingOwnTankOrWorking: false), "Multi-Feeder idle tank allows 3 simultaneous feeders");
        AssertEqual(2, DirectTankFeedRules.ComputeMaxExternalFeeders(hasMultiFeeder: true, tankerUsingOwnTankOrWorking: true), "Multi-Feeder milking/working tank allows 2 simultaneous feeders");

        // Port claim boundary checks
        AssertEqual(true, DirectTankFeedRules.CanClaimFeederPort(true, false, currentExternalFeederCount: 2, alreadyClaimedByFeeder: false), "3rd feeder can claim port on idle Multi-Feeder");
        AssertEqual(false, DirectTankFeedRules.CanClaimFeederPort(true, false, currentExternalFeederCount: 3, alreadyClaimedByFeeder: false), "4th feeder blocked on idle Multi-Feeder");
        AssertEqual(true, DirectTankFeedRules.CanClaimFeederPort(true, true, currentExternalFeederCount: 1, alreadyClaimedByFeeder: false), "2nd feeder can claim port on working Multi-Feeder");
        AssertEqual(false, DirectTankFeedRules.CanClaimFeederPort(true, true, currentExternalFeederCount: 2, alreadyClaimedByFeeder: false), "3rd feeder blocked while Multi-Feeder tanker is working");
        AssertEqual(true, DirectTankFeedRules.CanClaimFeederPort(true, true, currentExternalFeederCount: 2, alreadyClaimedByFeeder: true), "Existing 2 feeders remain valid while Multi-Feeder tanker works");

        // Drafted tanker combat protection
        AssertEqual(true, DirectTankFeedRules.CanUseTankerForExternalDirectAccess(false, true, false, tankerDrafted: false, false, false, false, false, true), "Idle undrafted tanker usable");
        AssertEqual(false, DirectTankFeedRules.CanUseTankerForExternalDirectAccess(false, true, false, tankerDrafted: true, false, false, false, false, true), "Drafted tanker strictly rejected to protect combat");
        AssertEqual(false, DirectTankFeedRules.CanUseTankerForExternalDirectAccess(samePawn: true, true, false, false, false, false, false, false, true), "Self external access rejected");
        AssertEqual(false, DirectTankFeedRules.CanUseTankerForExternalDirectAccess(false, true, false, false, false, false, false, tankerActivelyMoving: true, true), "Actively moving tanker rejected for pickup");

        // Pressurized fast direct-feed duration
        int fastMeal = DirectTankFeedRules.ComputeDirectFeedDurationTicks(200);
        AssertEqual(true, fastMeal < 200 && fastMeal >= DirectTankFeedRules.MinDirectFeedTicks, "Pressurized direct feed is strictly faster than vanilla 200 ticks");
        AssertEqual(80, fastMeal, "200 ticks / 2.5x = 80 ticks (~1.3s)");

        // Stationary hold never interferes with drafted, emergency, or player-forced jobs
        AssertEqual(true, DirectTankFeedRules.ShouldHoldTankerStationary(1, false, tankerDrafted: false, false, false, tankerInEmergencyJob: false, tankerInPlayerForcedJob: false), "Holds idle/working tanker stationary during active feed");
        AssertEqual(false, DirectTankFeedRules.ShouldHoldTankerStationary(1, false, tankerDrafted: true, false, false, false, false), "Never holds drafted tanker");
        AssertEqual(false, DirectTankFeedRules.ShouldHoldTankerStationary(1, false, false, false, false, tankerInEmergencyJob: true, false), "Never holds tanker in emergency job");
        AssertEqual(false, DirectTankFeedRules.ShouldHoldTankerStationary(1, false, false, false, false, false, tankerInPlayerForcedJob: true), "Never holds tanker executing a player-forced order");

        // Standard (non-Multi-Feeder) tanker briefly defers new ordinary work while an external feeder is actively plugged in
        AssertEqual(true, DirectTankFeedRules.ShouldDeferNewJobForActiveStandardFeeder(hasMultiFeeder: false, engagedExternalFeederCount: 1, false, false, false, false, false, false, false), "Standard tanker defers ordinary work while external feeder is actively engaged");
        AssertEqual(false, DirectTankFeedRules.ShouldDeferNewJobForActiveStandardFeeder(hasMultiFeeder: true, engagedExternalFeederCount: 2, false, false, false, false, false, false, false), "Multi-Feeder tanker never defers work (can milk while 2 pawns feed)");
        AssertEqual(false, DirectTankFeedRules.ShouldDeferNewJobForActiveStandardFeeder(false, 1, false, false, false, false, nextJobIsEmergency: true, false, false), "Never defers emergency job");
        AssertEqual(false, DirectTankFeedRules.ShouldDeferNewJobForActiveStandardFeeder(false, 1, false, false, false, false, false, nextJobIsPlayerForced: true, false), "Never defers player-forced job");
        AssertEqual(false, DirectTankFeedRules.ShouldDeferNewJobForActiveStandardFeeder(false, 1, false, false, false, false, false, false, nextJobIsIdleWait: true), "Does not replace idle wait with another wait");

        // FoodOptimality preference: prefers nearby equivalent-quality tanker (+15 bonus) without overriding Fine/Lavish meals
        AssertEqual(true, DirectTankFeedRules.ShouldPreferTankerOverVanillaFood(tankerFoodOptimality: 100f, vanillaFoodOptimality: 110f), "Pressurized +15 bonus prefers equivalent-quality liquid in nearby tanker");
        AssertEqual(false, DirectTankFeedRules.ShouldPreferTankerOverVanillaFood(tankerFoodOptimality: 100f, vanillaFoodOptimality: 160f), "Does not override Fine/Lavish meal with Nutrient Paste or raw Milk");
        AssertEqual(false, DirectTankFeedRules.ShouldPreferTankerOverVanillaFood(float.NaN, 100f), "Rejects non-finite optimality");

        // Tanker directly feeding patient/prisoner
        AssertEqual(true, DirectTankFeedRules.CanDirectFeedTargetFromTank(false, true, true, false, false, false, true, true), "Tanker can directly feed hungry patient");
        AssertEqual(false, DirectTankFeedRules.CanDirectFeedTargetFromTank(false, true, true, false, targetDrafted: true, false, true, true), "Does not feed drafted pawn");
        AssertEqual(false, DirectTankFeedRules.CanDirectFeedTargetFromTank(false, false, true, false, false, false, true, true), "Tankless pawn cannot direct-feed from tank");
    }
}
