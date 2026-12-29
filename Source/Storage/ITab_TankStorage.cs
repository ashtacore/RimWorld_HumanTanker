using System;
using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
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
        size = new Vector2(360f, 520f);
        labelKey = "HumanTanker_TabStorage";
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

            bool playerControlled = pawn.IsColonistPlayerControlled
                || pawn.IsPrisonerOfColony
                || pawn.IsSlaveOfColony;
            return playerControlled && TankUtility.HasTank(pawn);
        }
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
            tank.Notify_SettingsChanged();
        }

        y += 32f;

        // Fill status bars
        DrawChamberStatusBar(new Rect(rect.x, y, rect.width, 22f), tank, 0);
        y += 26f;

        if (tank.IsDualTank && !tank.ChambersLinked)
        {
            DrawChamberStatusBar(new Rect(rect.x, y, rect.width, 22f), tank, 1);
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

        // Refrigerated PipeNet pull toggle
        if (tank.HasRefrigeration)
        {
            Widgets.Label(new Rect(rect.x, y, rect.width, 20f), "Refrigerated tank: PipeNet pulls enabled.");
        }
        else
        {
            bool allowPull = tank.AllowPullFromRefrigeratedNet;
            Widgets.CheckboxLabeled(new Rect(rect.x, y, rect.width, 22f), "Allow pulling from refrigerated PipeNets", ref allowPull);
            tank.AllowPullFromRefrigeratedNet = allowPull;
        }

        y += 26f;

        // Liquid filter tree (guarded against stale Stack Gap cache)
        StackGapGuard.ClearStaleStackGapCache();
        Rect filterRect = new(rect.x, y, rect.width, rect.yMax - y);
        ThingFilterUI.UIState state = _selectedChamberIndex == 1 ? _filterStateB : _filterStateA;
        ThingFilterUI.DoThingFilterConfigWindow(
            filterRect,
            state,
            activeSettings.filter,
            LiquidCatalog.ParentFilter,
            openMask: 8);
        }
        finally
        {
            Text.Font = prevFont;
        }
    }

    private static void DrawChamberStatusBar(Rect barRect, Hediff_HumanTank tank, int chamberIndex)
    {
        float cap = tank.IsDualTank && !tank.ChambersLinked
            ? tank.TotalCapacityLiters * 0.5f
            : tank.TotalCapacityLiters;
        float stored = chamberIndex == 0 ? tank.StoredLitersA : tank.StoredLitersB;
        if (tank.IsDualTank && tank.ChambersLinked && chamberIndex == 0)
        {
            stored = tank.StoredLiters;
        }

        ThingDef? fluid = chamberIndex == 0 ? tank.ChamberALiquidDef : tank.ChamberBLiquidDef;
        string chamberLabel = tank.IsDualTank && !tank.ChambersLinked
            ? (chamberIndex == 0 ? "A" : "B")
            : "Tank";
        string fluidLabel = fluid != null ? fluid.LabelCap.ToString() : "Empty";
        float fillPct = cap > 0f ? Mathf.Clamp01(stored / cap) : 0f;

        Widgets.FillableBar(barRect, fillPct);
        TextAnchor prevAnchor = Text.Anchor;
        try
        {
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(barRect, $"{chamberLabel}: {fluidLabel} ({stored:F1}/{cap:F1} L)");
        }
        finally
        {
            Text.Anchor = prevAnchor;
        }
    }
}
