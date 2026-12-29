using HumanTanker.Core;
using Verse;

namespace HumanTanker.Mod;

public sealed class HumanTankerSettings : ModSettings
{
    public TankSettingsModel Model { get; } = new();

    public override void ExposeData()
    {
        base.ExposeData();

        Model.ClampAll();

        float baseCapacity = Model.BaseCapacityLiters;
        float dualMult = Model.DualTankCapacityMultiplier;
        float compMult = Model.CompressionValveMultiplier;
        float feedPenalty = Model.FeedingEfficiencyPenalty;
        float move0 = Model.MoveSpeedAt0Pct;
        float move25 = Model.MoveSpeedAt25Pct;
        float move50 = Model.MoveSpeedAt50Pct;
        float move75 = Model.MoveSpeedAt75Pct;
        float move100 = Model.MoveSpeedAt100Pct;
        float carry100 = Model.CarryCapacityPenaltyAt100Pct;
        float caravanWeight = Model.CaravanTankWeightFactor;
        float fridgeTemp = Model.RefrigeratedComfyTempShift;
        float autoFeed = Model.AutoFeedThreshold;
        float maxExplRadius = Model.ChemfuelExplosionMaxRadius;
        float compExplMult = Model.CompressedChemfuelExplosionMultiplier;
        float shrapnelExtra = Model.BoneShrapnelExtraRadius;
        float refuelSpeed = Model.RefuelSpeedMultiplier;
        float fermentDays = Model.FermentationDays;
        bool enableMood = Model.EnableMoodThought;
        bool enableDedicatedWork = Model.EnableDedicatedWorkTypes;
        bool debugLog = Model.DebugLogging;

        Scribe_Values.Look(ref baseCapacity, "baseCapacityLiters", TankSettingsModel.DefaultBaseCapacityLiters);
        Scribe_Values.Look(ref dualMult, "dualTankCapacityMultiplier", TankSettingsModel.DefaultDualTankCapacityMultiplier);
        Scribe_Values.Look(ref compMult, "compressionValveMultiplier", TankSettingsModel.DefaultCompressionValveMultiplier);
        Scribe_Values.Look(ref feedPenalty, "feedingEfficiencyPenalty", TankSettingsModel.DefaultFeedingEfficiencyPenalty);
        Scribe_Values.Look(ref move0, "moveSpeedAt0Pct", TankSettingsModel.DefaultMoveSpeedAt0Pct);
        Scribe_Values.Look(ref move25, "moveSpeedAt25Pct", TankSettingsModel.DefaultMoveSpeedAt25Pct);
        Scribe_Values.Look(ref move50, "moveSpeedAt50Pct", TankSettingsModel.DefaultMoveSpeedAt50Pct);
        Scribe_Values.Look(ref move75, "moveSpeedAt75Pct", TankSettingsModel.DefaultMoveSpeedAt75Pct);
        Scribe_Values.Look(ref move100, "moveSpeedAt100Pct", TankSettingsModel.DefaultMoveSpeedAt100Pct);
        Scribe_Values.Look(ref carry100, "carryCapacityPenaltyAt100Pct", TankSettingsModel.DefaultCarryCapacityPenaltyAt100Pct);
        Scribe_Values.Look(ref caravanWeight, "caravanTankWeightFactor", TankSettingsModel.DefaultCaravanTankWeightFactor);
        Scribe_Values.Look(ref fridgeTemp, "refrigeratedComfyTempShift", TankSettingsModel.DefaultRefrigeratedComfyTempShift);
        Scribe_Values.Look(ref autoFeed, "autoFeedThreshold", TankSettingsModel.DefaultAutoFeedThreshold);
        Scribe_Values.Look(ref maxExplRadius, "chemfuelExplosionMaxRadius", TankSettingsModel.DefaultChemfuelExplosionMaxRadius);
        Scribe_Values.Look(ref compExplMult, "compressedChemfuelExplosionMultiplier", TankSettingsModel.DefaultCompressedChemfuelExplosionMultiplier);
        Scribe_Values.Look(ref shrapnelExtra, "boneShrapnelExtraRadius", TankSettingsModel.DefaultBoneShrapnelExtraRadius);
        Scribe_Values.Look(ref refuelSpeed, "refuelSpeedMultiplier", TankSettingsModel.DefaultRefuelSpeedMultiplier);
        Scribe_Values.Look(ref fermentDays, "fermentationDays", TankSettingsModel.DefaultFermentationDays);
        Scribe_Values.Look(ref enableMood, "enableMoodThought", TankSettingsModel.DefaultEnableMoodThought);
        Scribe_Values.Look(ref enableDedicatedWork, "enableDedicatedWorkTypes", TankSettingsModel.DefaultEnableDedicatedWorkTypes);
        Scribe_Values.Look(ref debugLog, "debugLogging", TankSettingsModel.DefaultDebugLogging);

        Model.BaseCapacityLiters = baseCapacity;
        Model.DualTankCapacityMultiplier = dualMult;
        Model.CompressionValveMultiplier = compMult;
        Model.FeedingEfficiencyPenalty = feedPenalty;
        Model.MoveSpeedAt0Pct = move0;
        Model.MoveSpeedAt25Pct = move25;
        Model.MoveSpeedAt50Pct = move50;
        Model.MoveSpeedAt75Pct = move75;
        Model.MoveSpeedAt100Pct = move100;
        Model.CarryCapacityPenaltyAt100Pct = carry100;
        Model.CaravanTankWeightFactor = caravanWeight;
        Model.RefrigeratedComfyTempShift = fridgeTemp;
        Model.AutoFeedThreshold = autoFeed;
        Model.ChemfuelExplosionMaxRadius = maxExplRadius;
        Model.CompressedChemfuelExplosionMultiplier = compExplMult;
        Model.BoneShrapnelExtraRadius = shrapnelExtra;
        Model.RefuelSpeedMultiplier = refuelSpeed;
        Model.FermentationDays = fermentDays;
        Model.EnableMoodThought = enableMood;
        Model.EnableDedicatedWorkTypes = enableDedicatedWork;
        Model.DebugLogging = debugLog;

        Model.ClampAll();
    }
}
