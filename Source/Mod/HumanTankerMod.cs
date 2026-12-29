using HumanTanker.Core;
using UnityEngine;
using Verse;

namespace HumanTanker.Mod;

public sealed class HumanTankerMod : Verse.Mod
{
    private Vector2 _scrollPosition = Vector2.zero;
    private float _viewHeight = 1150f;

    public static HumanTankerSettings? SettingsInstance { get; private set; }

    public static TankSettingsModel Settings => SettingsInstance?.Model ?? FallbackModel;

    private static readonly TankSettingsModel FallbackModel = new();

    public HumanTankerMod(ModContentPack content) : base(content)
    {
        SettingsInstance = GetSettings<HumanTankerSettings>();
    }

    public override string SettingsCategory() => "Human Tanker";

    public override void DoSettingsWindowContents(Rect inRect)
    {
        TankSettingsModel model = Settings;
        float contentHeight = Mathf.Max(_viewHeight, inRect.height);
        Rect viewRect = new(0f, 0f, inRect.width - 20f, contentHeight);

        Widgets.BeginScrollView(inRect, ref _scrollPosition, viewRect);
        try
        {
            Listing_Standard list = new() { maxOneColumn = true };
            list.Begin(viewRect);
            try
            {

            list.Label($"Base Tank Capacity: {model.BaseCapacityLiters:F1} L");
            model.BaseCapacityLiters = list.Slider(model.BaseCapacityLiters, 2f, 50f);

            list.Label($"Dual Tank Capacity Multiplier: {model.DualTankCapacityMultiplier:F2}x");
            model.DualTankCapacityMultiplier = list.Slider(model.DualTankCapacityMultiplier, 1f, 4f);

            list.Label($"Compression Valve Multiplier: {model.CompressionValveMultiplier:F2}x");
            model.CompressionValveMultiplier = list.Slider(model.CompressionValveMultiplier, 1f, 4f);

            list.Label($"Non-AutoFeed Feeding Efficiency Penalty: {model.FeedingEfficiencyPenalty * 100f:F0}%");
            model.FeedingEfficiencyPenalty = list.Slider(model.FeedingEfficiencyPenalty, 0f, 0.50f);

            list.GapLine();
            list.Label("Movement Speed Modifiers by Fill %");

            list.Label($"  0% Full: {model.MoveSpeedAt0Pct * 100f:+0;-0;0}%");
            model.MoveSpeedAt0Pct = list.Slider(model.MoveSpeedAt0Pct, -0.50f, 0.50f);

            list.Label($"  25% Full: {model.MoveSpeedAt25Pct * 100f:+0;-0;0}%");
            model.MoveSpeedAt25Pct = list.Slider(model.MoveSpeedAt25Pct, -0.60f, 0.50f);

            list.Label($"  50% Full: {model.MoveSpeedAt50Pct * 100f:+0;-0;0}%");
            model.MoveSpeedAt50Pct = list.Slider(model.MoveSpeedAt50Pct, -0.75f, 0.50f);

            list.Label($"  75% Full: {model.MoveSpeedAt75Pct * 100f:+0;-0;0}%");
            model.MoveSpeedAt75Pct = list.Slider(model.MoveSpeedAt75Pct, -0.80f, 0.50f);

            list.Label($"  100% Full: {model.MoveSpeedAt100Pct * 100f:+0;-0;0}%");
            model.MoveSpeedAt100Pct = list.Slider(model.MoveSpeedAt100Pct, -0.85f, 0.50f);

            list.Label($"On-Map Carry Capacity Penalty at 100% Full: {model.CarryCapacityPenaltyAt100Pct * 100f:F0}%");
            model.CarryCapacityPenaltyAt100Pct = list.Slider(model.CarryCapacityPenaltyAt100Pct, -0.75f, 0f);

            list.Label($"Caravan Tank Weight Factor: {model.CaravanTankWeightFactor * 100f:F0}%");
            model.CaravanTankWeightFactor = list.Slider(model.CaravanTankWeightFactor, 0f, 1f);

            list.GapLine();
            list.Label($"Refrigerated Tank Comfy Temp Shift: +{model.RefrigeratedComfyTempShift:F1} C");
            model.RefrigeratedComfyTempShift = list.Slider(model.RefrigeratedComfyTempShift, 0f, 25f);

            list.Label($"Auto-Feed Trigger Threshold: {model.AutoFeedThreshold * 100f:F0}% food");
            model.AutoFeedThreshold = list.Slider(model.AutoFeedThreshold, 0.10f, 0.80f);

            list.Label($"Refuel Speed Multiplier from Tank: {model.RefuelSpeedMultiplier:F2}x");
            model.RefuelSpeedMultiplier = list.Slider(model.RefuelSpeedMultiplier, 1f, 4f);

            list.Label($"Fermentation Duration: {model.FermentationDays:F1} days");
            model.FermentationDays = list.Slider(model.FermentationDays, 1f, 20f);

            list.Label($"Chemfuel Explosion Max Radius: {model.ChemfuelExplosionMaxRadius:F1} tiles");
            model.ChemfuelExplosionMaxRadius = list.Slider(model.ChemfuelExplosionMaxRadius, 2f, 15f);

            list.Label($"Compressed Chemfuel Explosion Multiplier: {model.CompressedChemfuelExplosionMultiplier:F2}x");
            model.CompressedChemfuelExplosionMultiplier = list.Slider(model.CompressedChemfuelExplosionMultiplier, 1f, 2f);

            list.Label($"Bone Shrapnel Extra Radius: +{model.BoneShrapnelExtraRadius:F1} tiles");
            model.BoneShrapnelExtraRadius = list.Slider(model.BoneShrapnelExtraRadius, 0f, 5f);

            list.GapLine();
            bool enableMood = model.EnableMoodThought;
            list.CheckboxLabeled("Enable tanker mood thought (Body Modders/Transhumanists like it)", ref enableMood);
            model.EnableMoodThought = enableMood;

            bool dedicatedWork = model.EnableDedicatedWorkTypes;
            list.CheckboxLabeled("Enable dedicated Fill/Dispense work types (requires restart)", ref dedicatedWork);
            model.EnableDedicatedWorkTypes = dedicatedWork;

            bool debugLogging = model.DebugLogging;
            list.CheckboxLabeled("Enable debug logging", ref debugLogging);
            model.DebugLogging = debugLogging;

            list.Gap();
            if (list.ButtonText("Reset to defaults"))
            {
                model.ResetToDefaults();
            }

            _viewHeight = list.CurHeight + 24f;
            }
            finally
            {
                list.End();
            }
        }
        finally
        {
            Widgets.EndScrollView();
        }

        model.ClampAll();
    }
}
