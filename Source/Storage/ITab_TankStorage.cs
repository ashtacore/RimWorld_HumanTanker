using System;
using System.Collections.Generic;
using HumanTanker.Implants;
using HumanTanker.Integrations;
using RimWorld;
using UnityEngine;
using Verse;

namespace HumanTanker.Storage;

/// <summary>
/// Custom pawn tank storage tab declared in HumanTanker.dll (outside Assembly-CSharp),
/// which natively prevents Stack Gap's PatchFillTab from injecting its stack slider.
/// </summary>
public sealed class ITab_TankStorage : ITab
{
    private readonly ThingFilterUI.UIState _filterStateA = new();
    private readonly ThingFilterUI.UIState _filterStateB = new();
    private int _selectedChamberIndex;

    public ITab_TankStorage()
    {
        size = new Vector2(360f, 480f);
        labelKey = "HumanTanker_TabStorage";
    }

    protected override void UpdateSize()
    {
        base.UpdateSize();
        // Reserve 30px for the inspect tab strip plus 12px top screen margin so the tab never clips
        // off-screen at 720p or alongside taller inspect panes such as RimHUD.
        float availableHeight = PaneTopY - 42f;
        size = new Vector2(360f, Mathf.Clamp(availableHeight, 320f, 520f));
    }

    public override bool IsVisible
    {
        get
        {
            Pawn? pawn = SelPawn;
            if (pawn == null || pawn.Dead)
            {
                return false;
            }

            bool playerOwned = pawn.IsColonist
                || pawn.IsPrisonerOfColony
                || pawn.IsSlaveOfColony;
            return playerOwned && TankUtility.HasTank(pawn);
        }
    }

    public override void OnOpen()
    {
        base.OnOpen();
        _filterStateA.quickSearch.Reset();
        _filterStateB.quickSearch.Reset();
    }

    public override void Notify_ClickOutsideWindow()
    {
        base.Notify_ClickOutsideWindow();
        _filterStateA.quickSearch.Unfocus();
        _filterStateB.quickSearch.Unfocus();
    }

    protected override void FillTab()
    {
        Pawn? pawn = SelPawn;
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null)
        {
            return;
        }

        if (!tank.IsDualTank || tank.ChambersLinked)
        {
            _selectedChamberIndex = 0;
        }

        GameFont prevFont = Text.Font;
        try
        {
            Text.Font = GameFont.Small;
            Rect rect = new Rect(0f, 0f, size.x, size.y).ContractedBy(10f);
            float y = rect.y;

            // Header: Priority + Copy/Paste
            StorageSettings activeSettings = tank.GetStoreSettingsForChamber(_selectedChamberIndex);
            Rect priorityRect = new(rect.x, y, 160f, 26f);
            if (Widgets.ButtonText(priorityRect, $"Priority: {activeSettings.Priority.Label().CapitalizeFirst()}"))
            {
                List<FloatMenuOption> options = new();
                foreach (StoragePriority priority in Enum.GetValues(typeof(StoragePriority)))
                {
                    if (priority == StoragePriority.Unstored)
                    {
                        continue;
                    }

                    StoragePriority localPriority = priority;
                    options.Add(new FloatMenuOption(localPriority.Label().CapitalizeFirst(), () =>
                    {
                        activeSettings.Priority = localPriority;
                        tank.Notify_SettingsChanged();
                    }));
                }

                Find.WindowStack.Add(new FloatMenu(options));
            }

            Rect copyRect = new(rect.xMax - 124f, y, 58f, 26f);
            if (Widgets.ButtonText(copyRect, "Copy"))
            {
                StorageSettingsClipboard.Copy(activeSettings);
            }

            Rect pasteRect = new(rect.xMax - 62f, y, 62f, 26f);
            if (StorageSettingsClipboard.HasCopiedSettings && Widgets.ButtonText(pasteRect, "Paste"))
            {
                StorageSettingsClipboard.PasteInto(activeSettings);
                activeSettings.filter.AllowedHitPointsPercents = FloatRange.ZeroToOne;
                activeSettings.filter.AllowedQualityLevels = QualityRange.All;
                activeSettings.filter.allowedHitPointsConfigurable = false;
                activeSettings.filter.allowedQualitiesConfigurable = false;
                tank.Notify_SettingsChanged();
            }

            y += 32f;

            // Fill status bars + rot/fermentation timers
            bool showSeparateChambers = tank.IsDualTank
                && (!tank.ChambersLinked
                    || (tank.ChamberALiquidDef != null && tank.ChamberBLiquidDef != null && tank.ChamberALiquidDef != tank.ChamberBLiquidDef));

            DrawChamberStatusBar(new Rect(rect.x, y, rect.width, 22f), tank, 0, showSeparateChambers);
            y += 26f;

            if (showSeparateChambers)
            {
                DrawChamberStatusBar(new Rect(rect.x, y, rect.width, 22f), tank, 1, showSeparateChambers);
                y += 26f;
            }

            // Capacity % slider
            float effectiveLiters = tank.EffectiveCapacityLiters;
            Widgets.Label(new Rect(rect.x, y, rect.width, 20f), $"Capacity Limit: {tank.CapacityLimitFraction * 100f:F0}% ({effectiveLiters:F1} / {tank.TotalCapacityLiters:F1} L)");
            y += 20f;
            tank.CapacityLimitFraction = Widgets.HorizontalSlider(new Rect(rect.x, y, rect.width, 20f), tank.CapacityLimitFraction, 0f, 1f, middleAlignment: false, roundTo: 0.05f);
            y += 24f;

            // Dual Tank linking & chamber selector
            if (tank.IsDualTank)
            {
                bool linked = tank.ChambersLinked;
                Widgets.CheckboxLabeled(new Rect(rect.x, y, rect.width, 22f), "Link chambers (2x single liquid)", ref linked);
                if (linked != tank.ChambersLinked)
                {
                    tank.ChambersLinked = linked;
                    _selectedChamberIndex = 0;
                }

                y += 24f;

                if (!tank.ChambersLinked)
                {
                    float halfWidth = (rect.width - 6f) * 0.5f;
                    if (Widgets.ButtonText(new Rect(rect.x, y, halfWidth, 24f), _selectedChamberIndex == 0 ? "[Chamber A]" : "Chamber A"))
                    {
                        _selectedChamberIndex = 0;
                    }

                    if (Widgets.ButtonText(new Rect(rect.x + halfWidth + 6f, y, halfWidth, 24f), _selectedChamberIndex == 1 ? "[Chamber B]" : "Chamber B"))
                    {
                        _selectedChamberIndex = 1;
                    }

                    y += 28f;
                }
            }

            // Refrigerated PipeNet pull toggle (default ON for Refrigerated Tank, default OFF otherwise; always toggleable)
            bool allowPull = tank.EffectiveAllowPullFromRefrigeratedNet;
            Rect pullRect = new(rect.x, y, rect.width, 22f);
            string pullLabel = tank.HasRefrigeration
                ? "Pull from refrigerated PipeNets (chilled)"
                : "Pull from refrigerated PipeNets";
            Widgets.CheckboxLabeled(pullRect, pullLabel, ref allowPull);
            TooltipHandler.TipRegion(pullRect, tank.HasRefrigeration
                ? "Refrigerated tank: safely pulls from refrigerated PipeNets by default."
                : "Unrefrigerated tank: disabled by default to prevent pulling chilled fluid that will spoil in an unrefrigerated tank.");
            if (allowPull != tank.EffectiveAllowPullFromRefrigeratedNet)
            {
                tank.AllowPullFromRefrigeratedNetOverride = allowPull;
            }

            y += 24f;

            // Liquid filter tree (guarded against stale Stack Gap cache; hide irrelevant HP/quality sliders)
            StackGapGuard.ClearStaleStackGapCache();
            Rect filterRect = new(rect.x, y, rect.width, Mathf.Max(80f, rect.yMax - y));
            ThingFilterUI.UIState state = _selectedChamberIndex == 1 ? _filterStateB : _filterStateA;
            ThingFilterUI.DoThingFilterConfigWindow(
                filterRect,
                state,
                activeSettings.filter,
                LiquidCatalog.ParentFilter,
                openMask: 8,
                forceHideHitPointsConfig: true,
                forceHideQualityConfig: true);
        }
        finally
        {
            Text.Font = prevFont;
        }
    }

    private static void DrawChamberStatusBar(Rect barRect, Hediff_HumanTank tank, int chamberIndex, bool showSeparateChambers)
    {
        float cap = showSeparateChambers
            ? tank.TotalCapacityLiters * 0.5f
            : tank.TotalCapacityLiters;
        float stored;
        ThingDef? fluid;
        float fermentProg;
        bool inspectBoth = !showSeparateChambers && tank.IsDualTank && chamberIndex == 0;

        if (inspectBoth)
        {
            stored = tank.StoredLiters;
            fluid = tank.ChamberALiquidDef ?? tank.ChamberBLiquidDef;
            fermentProg = MathF.Max(
                tank.ChamberA.Count > 0 ? tank.FermentationProgressA : 0f,
                tank.ChamberB.Count > 0 ? tank.FermentationProgressB : 0f);
        }
        else if (!showSeparateChambers && chamberIndex == 0)
        {
            stored = tank.StoredLiters;
            fluid = tank.ChamberALiquidDef ?? tank.ChamberBLiquidDef;
            fermentProg = tank.ChamberA.Count > 0 ? tank.FermentationProgressA : tank.FermentationProgressB;
        }
        else
        {
            stored = chamberIndex == 0 ? tank.StoredLitersA : tank.StoredLitersB;
            fluid = chamberIndex == 0 ? tank.ChamberALiquidDef : tank.ChamberBLiquidDef;
            fermentProg = chamberIndex == 0 ? tank.FermentationProgressA : tank.FermentationProgressB;
        }

        string chamberLabel = showSeparateChambers
            ? (chamberIndex == 0 ? "A" : "B")
            : "Tank";
        string fluidLabel = fluid != null ? fluid.LabelCap.ToString() : "Empty";
        string statusSuffix = BuildStatusSuffix(tank, chamberIndex, inspectBoth, fluid, fermentProg);
        float fillPct = cap > 0f ? Mathf.Clamp01(stored / cap) : 0f;

        Widgets.FillableBar(barRect, fillPct);
        TextAnchor prevAnchor = Text.Anchor;
        try
        {
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(barRect, $"{chamberLabel}: {fluidLabel} ({stored:F1}/{cap:F1} L){statusSuffix}");
        }
        finally
        {
            Text.Anchor = prevAnchor;
        }
    }

    private static string BuildStatusSuffix(
        Hediff_HumanTank tank,
        int chamberIndex,
        bool inspectBoth,
        ThingDef? fluid,
        float fermentProgress)
    {
        if (fluid == null)
        {
            return string.Empty;
        }

        if (tank.HasFermentation && FermentationCatalog.IsFermentable(fluid))
        {
            return $" · Ferment {fermentProgress * 100f:F0}%";
        }

        bool hasPerishable = false;
        bool anyRotting = false;
        int minActiveRotTicks = int.MaxValue;

        if (inspectBoth)
        {
            ScanContainerRot(tank.ChamberA, ref hasPerishable, ref anyRotting, ref minActiveRotTicks);
            ScanContainerRot(tank.ChamberB, ref hasPerishable, ref anyRotting, ref minActiveRotTicks);
        }
        else
        {
            ThingOwner<Thing> container = chamberIndex == 0 ? tank.ChamberA : tank.ChamberB;
            ScanContainerRot(container, ref hasPerishable, ref anyRotting, ref minActiveRotTicks);
        }

        if (!hasPerishable)
        {
            return string.Empty;
        }

        if (anyRotting)
        {
            return " · Rotting";
        }

        if (tank.HasRefrigeration || minActiveRotTicks >= 72000000)
        {
            return " · Frozen";
        }

        if (minActiveRotTicks < int.MaxValue && minActiveRotTicks >= 0)
        {
            return $" · Rots {minActiveRotTicks.ToStringTicksToPeriod(allowSeconds: false, shortForm: true)}";
        }

        return string.Empty;
    }

    private static void ScanContainerRot(
        ThingOwner<Thing> container,
        ref bool hasPerishable,
        ref bool anyRotting,
        ref int minActiveRotTicks)
    {
        for (int i = 0; i < container.Count; i++)
        {
            Thing thing = container[i];
            CompRottable? rot = thing?.TryGetComp<CompRottable>();
            if (rot == null)
            {
                continue;
            }

            hasPerishable = true;
            if (rot.Stage != RotStage.Fresh)
            {
                anyRotting = true;
                continue;
            }

            float rotRate = GenTemperature.RotRateAtTemperature(Mathf.RoundToInt(thing!.AmbientTemperature));
            if (rotRate < 0.001f)
            {
                if (minActiveRotTicks == int.MaxValue)
                {
                    minActiveRotTicks = 72000000;
                }

                continue;
            }

            int ticks = rot.TicksUntilRotAtCurrentTemp;
            if (ticks < minActiveRotTicks)
            {
                minActiveRotTicks = ticks;
            }
        }
    }
}
