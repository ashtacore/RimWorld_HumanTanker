using System;

namespace HumanTanker.Core;

public sealed class TankSettingsModel
{
    public const float DefaultBaseCapacityLiters = 10f;
    public const float DefaultDualTankCapacityMultiplier = 2f;
    public const float DefaultCompressionValveMultiplier = 2f;
    public const float DefaultFeedingEfficiencyPenalty = 0.15f;
    public const float DefaultMoveSpeedAt0Pct = 0.15f;
    public const float DefaultMoveSpeedAt25Pct = 0f;
    public const float DefaultMoveSpeedAt50Pct = -0.12f;
    public const float DefaultMoveSpeedAt75Pct = -0.25f;
    public const float DefaultMoveSpeedAt100Pct = -0.40f;
    public const float DefaultCarryCapacityPenaltyAt100Pct = -0.35f;
    public const float DefaultCaravanTankWeightFactor = 0.50f;
    public const float DefaultRefrigeratedComfyTempShift = 9f;
    public const float DefaultAutoFeedThreshold = 0.30f;
    public const float DefaultChemfuelExplosionMaxRadius = 7.9f;
    public const float DefaultCompressedChemfuelExplosionMultiplier = 1.35f;
    public const float DefaultBoneShrapnelExtraRadius = 2.0f;
    public const float DefaultRefuelSpeedMultiplier = 1.75f;
    public const float DefaultFermentationDays = 6.0f;
    public const bool DefaultEnableMoodThought = true;
    public const bool DefaultEnableDedicatedWorkTypes = false;
    public const bool DefaultDebugLogging = false;

    public float BaseCapacityLiters { get; set; } = DefaultBaseCapacityLiters;
    public float DualTankCapacityMultiplier { get; set; } = DefaultDualTankCapacityMultiplier;
    public float CompressionValveMultiplier { get; set; } = DefaultCompressionValveMultiplier;
    public float FeedingEfficiencyPenalty { get; set; } = DefaultFeedingEfficiencyPenalty;
    public float MoveSpeedAt0Pct { get; set; } = DefaultMoveSpeedAt0Pct;
    public float MoveSpeedAt25Pct { get; set; } = DefaultMoveSpeedAt25Pct;
    public float MoveSpeedAt50Pct { get; set; } = DefaultMoveSpeedAt50Pct;
    public float MoveSpeedAt75Pct { get; set; } = DefaultMoveSpeedAt75Pct;
    public float MoveSpeedAt100Pct { get; set; } = DefaultMoveSpeedAt100Pct;
    public float CarryCapacityPenaltyAt100Pct { get; set; } = DefaultCarryCapacityPenaltyAt100Pct;
    public float CaravanTankWeightFactor { get; set; } = DefaultCaravanTankWeightFactor;
    public float RefrigeratedComfyTempShift { get; set; } = DefaultRefrigeratedComfyTempShift;
    public float AutoFeedThreshold { get; set; } = DefaultAutoFeedThreshold;
    public float ChemfuelExplosionMaxRadius { get; set; } = DefaultChemfuelExplosionMaxRadius;
    public float CompressedChemfuelExplosionMultiplier { get; set; } = DefaultCompressedChemfuelExplosionMultiplier;
    public float BoneShrapnelExtraRadius { get; set; } = DefaultBoneShrapnelExtraRadius;
    public float RefuelSpeedMultiplier { get; set; } = DefaultRefuelSpeedMultiplier;
    public float FermentationDays { get; set; } = DefaultFermentationDays;
    public bool EnableMoodThought { get; set; } = DefaultEnableMoodThought;
    public bool EnableDedicatedWorkTypes { get; set; } = DefaultEnableDedicatedWorkTypes;
    public bool DebugLogging { get; set; } = DefaultDebugLogging;

    public void ResetToDefaults()
    {
        BaseCapacityLiters = DefaultBaseCapacityLiters;
        DualTankCapacityMultiplier = DefaultDualTankCapacityMultiplier;
        CompressionValveMultiplier = DefaultCompressionValveMultiplier;
        FeedingEfficiencyPenalty = DefaultFeedingEfficiencyPenalty;
        MoveSpeedAt0Pct = DefaultMoveSpeedAt0Pct;
        MoveSpeedAt25Pct = DefaultMoveSpeedAt25Pct;
        MoveSpeedAt50Pct = DefaultMoveSpeedAt50Pct;
        MoveSpeedAt75Pct = DefaultMoveSpeedAt75Pct;
        MoveSpeedAt100Pct = DefaultMoveSpeedAt100Pct;
        CarryCapacityPenaltyAt100Pct = DefaultCarryCapacityPenaltyAt100Pct;
        CaravanTankWeightFactor = DefaultCaravanTankWeightFactor;
        RefrigeratedComfyTempShift = DefaultRefrigeratedComfyTempShift;
        AutoFeedThreshold = DefaultAutoFeedThreshold;
        ChemfuelExplosionMaxRadius = DefaultChemfuelExplosionMaxRadius;
        CompressedChemfuelExplosionMultiplier = DefaultCompressedChemfuelExplosionMultiplier;
        BoneShrapnelExtraRadius = DefaultBoneShrapnelExtraRadius;
        RefuelSpeedMultiplier = DefaultRefuelSpeedMultiplier;
        FermentationDays = DefaultFermentationDays;
        EnableMoodThought = DefaultEnableMoodThought;
        EnableDedicatedWorkTypes = DefaultEnableDedicatedWorkTypes;
        DebugLogging = DefaultDebugLogging;
    }

    public void ClampAll()
    {
        BaseCapacityLiters = ClampFinite(BaseCapacityLiters, 2f, 50f, DefaultBaseCapacityLiters);
        DualTankCapacityMultiplier = ClampFinite(DualTankCapacityMultiplier, 1f, 4f, DefaultDualTankCapacityMultiplier);
        CompressionValveMultiplier = ClampFinite(CompressionValveMultiplier, 1f, 4f, DefaultCompressionValveMultiplier);
        FeedingEfficiencyPenalty = ClampFinite(FeedingEfficiencyPenalty, 0f, 0.50f, DefaultFeedingEfficiencyPenalty);
        MoveSpeedAt0Pct = ClampFinite(MoveSpeedAt0Pct, -0.50f, 0.50f, DefaultMoveSpeedAt0Pct);
        MoveSpeedAt25Pct = ClampFinite(MoveSpeedAt25Pct, -0.60f, 0.50f, DefaultMoveSpeedAt25Pct);
        MoveSpeedAt50Pct = ClampFinite(MoveSpeedAt50Pct, -0.75f, 0.50f, DefaultMoveSpeedAt50Pct);
        MoveSpeedAt75Pct = ClampFinite(MoveSpeedAt75Pct, -0.80f, 0.50f, DefaultMoveSpeedAt75Pct);
        MoveSpeedAt100Pct = ClampFinite(MoveSpeedAt100Pct, -0.85f, 0.50f, DefaultMoveSpeedAt100Pct);
        CarryCapacityPenaltyAt100Pct = ClampFinite(CarryCapacityPenaltyAt100Pct, -0.75f, 0f, DefaultCarryCapacityPenaltyAt100Pct);
        CaravanTankWeightFactor = ClampFinite(CaravanTankWeightFactor, 0f, 1f, DefaultCaravanTankWeightFactor);
        RefrigeratedComfyTempShift = ClampFinite(RefrigeratedComfyTempShift, 0f, 25f, DefaultRefrigeratedComfyTempShift);
        AutoFeedThreshold = ClampFinite(AutoFeedThreshold, 0.10f, 0.80f, DefaultAutoFeedThreshold);
        ChemfuelExplosionMaxRadius = ClampFinite(ChemfuelExplosionMaxRadius, 2f, 15f, DefaultChemfuelExplosionMaxRadius);
        CompressedChemfuelExplosionMultiplier = ClampFinite(CompressedChemfuelExplosionMultiplier, 1f, 2f, DefaultCompressedChemfuelExplosionMultiplier);
        BoneShrapnelExtraRadius = ClampFinite(BoneShrapnelExtraRadius, 0f, 5f, DefaultBoneShrapnelExtraRadius);
        RefuelSpeedMultiplier = ClampFinite(RefuelSpeedMultiplier, 1f, 4f, DefaultRefuelSpeedMultiplier);
        FermentationDays = ClampFinite(FermentationDays, 1f, 20f, DefaultFermentationDays);
    }

    private static float ClampFinite(float value, float min, float max, float fallback)
    {
        if (!float.IsFinite(value))
        {
            return fallback;
        }

        return Math.Clamp(value, min, max);
    }
}
