using System;
using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Mod;
using RimWorld;
using Verse;

namespace HumanTanker.Implants;

public sealed class Hediff_HumanTank : Hediff_AddedPart, IThingHolder
{
    private ThingOwner<Thing> _chamberA;
    private ThingOwner<Thing> _chamberB;
    private readonly ChamberChildHolder _chamberBHolder;

    private const int PeriodicCheckIntervalTicks = 250;

    private bool _chambersLinked;
    private float _capacityLimitFraction = 1f;
    private bool _hasAutoFeed;
    private bool _hasRefrigeration;
    private bool _hasCompressionValve;
    private bool _hasFermentation;
    private float _fermentationProgressA;
    private float _fermentationProgressB;
    private KidneySide? _occupiedKidneySide;

    public Hediff_HumanTank()
    {
        _chamberA = new ThingOwner<Thing>(this);
        _chamberBHolder = new ChamberChildHolder(this);
        _chamberB = new ThingOwner<Thing>(_chamberBHolder);
    }

    public bool IsDualTank => def == HumanTankerDefOf.HumanTanker_DualTank;

    public bool ChambersLinked
    {
        get => IsDualTank && _chambersLinked;
        set => _chambersLinked = IsDualTank && value;
    }

    public float CapacityLimitFraction
    {
        get => _capacityLimitFraction;
        set => _capacityLimitFraction = Math.Clamp(float.IsFinite(value) ? value : 1f, 0f, 1f);
    }

    public bool HasAutoFeed
    {
        get => _hasAutoFeed;
        set => _hasAutoFeed = value;
    }

    public bool HasRefrigeration
    {
        get => _hasRefrigeration;
        set => _hasRefrigeration = value;
    }

    public bool HasCompressionValve
    {
        get => _hasCompressionValve;
        set => _hasCompressionValve = value;
    }

    public bool HasFermentation
    {
        get => _hasFermentation;
        set => _hasFermentation = value;
    }

    public KidneySide? OccupiedKidneySide
    {
        get => _occupiedKidneySide;
        set => _occupiedKidneySide = value;
    }

    public ThingOwner<Thing> ChamberA => _chamberA;

    public ThingOwner<Thing> ChamberB => _chamberB;

    public float TotalCapacityLiters =>
        TankMath.ComputeTotalCapacityLiters(HumanTankerMod.Settings, IsDualTank, HasCompressionValve);

    public float EffectiveCapacityLiters =>
        TankMath.ComputeEffectiveCapacityLiters(HumanTankerMod.Settings, IsDualTank, HasCompressionValve, CapacityLimitFraction);

    public float StoredLitersA => ComputeContainerLiters(_chamberA);

    public float StoredLitersB => IsDualTank ? ComputeContainerLiters(_chamberB) : 0f;

    public float StoredLiters => StoredLitersA + StoredLitersB;

    public float FillFraction => TankMath.ComputeFillFraction(StoredLiters, TotalCapacityLiters);

    public ThingDef? ChamberALiquidDef => _chamberA.Count > 0 ? _chamberA[0].def : null;

    public ThingDef? ChamberBLiquidDef => IsDualTank && _chamberB.Count > 0 ? _chamberB[0].def : null;

    public float FermentationProgressA => _fermentationProgressA;

    public float FermentationProgressB => _fermentationProgressB;

    public bool HasAttachment(TankAttachmentKind kind) => kind switch
    {
        TankAttachmentKind.AutoFeed => _hasAutoFeed,
        TankAttachmentKind.Refrigeration => _hasRefrigeration,
        TankAttachmentKind.CompressionValve => _hasCompressionValve,
        TankAttachmentKind.Fermentation => _hasFermentation,
        _ => false
    };

    public void SetAttachment(TankAttachmentKind kind, bool enabled)
    {
        switch (kind)
        {
            case TankAttachmentKind.AutoFeed:
                _hasAutoFeed = enabled;
                break;
            case TankAttachmentKind.Refrigeration:
                _hasRefrigeration = enabled;
                break;
            case TankAttachmentKind.CompressionValve:
                _hasCompressionValve = enabled;
                break;
            case TankAttachmentKind.Fermentation:
                _hasFermentation = enabled;
                if (!enabled)
                {
                    _fermentationProgressA = 0f;
                    _fermentationProgressB = 0f;
                }
                break;
        }
    }

    public override string LabelInBrackets =>
        $"{StoredLiters:F1}/{TotalCapacityLiters:F1} L ({FillFraction * 100f:F0}%)";

    public override string TipStringExtra
    {
        get
        {
            List<string> mods = new(4);
            if (_hasAutoFeed) mods.Add("Auto-Feed");
            if (_hasRefrigeration) mods.Add("Refrigerated");
            if (_hasCompressionValve) mods.Add("Compressed");
            if (_hasFermentation) mods.Add("Fermentation");

            string baseTip = base.TipStringExtra;
            if (mods.Count == 0)
            {
                return baseTip;
            }

            string modulesLine = "Modules: " + string.Join(", ", mods);
            if (_hasFermentation && (_fermentationProgressA > 0f || _fermentationProgressB > 0f))
            {
                float maxProg = MathF.Max(_fermentationProgressA, _fermentationProgressB);
                modulesLine += $"\nFermentation progress: {maxProg * 100f:F0}%";
            }

            return string.IsNullOrEmpty(baseTip) ? modulesLine : baseTip + "\n" + modulesLine;
        }
    }

    public int TryAddLiquid(Thing source)
    {
        if (source == null || source.Destroyed || source.stackCount <= 0)
        {
            return 0;
        }

        TankAllocationPlan plan = DualTankAllocator.PlanInsertion(
            IsDualTank,
            ChambersLinked,
            TotalCapacityLiters,
            CapacityLimitFraction,
            source.def.defName,
            source.def.BaseMass,
            source.stackCount,
            ChamberALiquidDef?.defName,
            StoredLitersA,
            ChamberBLiquidDef?.defName,
            StoredLitersB);

        if (plan.TotalAdded <= 0)
        {
            return 0;
        }

        int added = 0;
        if (plan.AddToChamberA > 0)
        {
            added += TransferToChamber(source, _chamberA, plan.AddToChamberA);
        }

        if (plan.AddToChamberB > 0 && !source.Destroyed && source.stackCount > 0)
        {
            added += TransferToChamber(source, _chamberB, plan.AddToChamberB);
        }

        return added;
    }

    public void DrainAllToMap()
    {
        Map? map = pawn?.MapHeld;
        IntVec3 pos = pawn?.PositionHeld ?? IntVec3.Invalid;

        if (map != null && pos.IsValid)
        {
            _chamberA.TryDropAll(pos, map, ThingPlaceMode.Near);
            _chamberB.TryDropAll(pos, map, ThingPlaceMode.Near);
        }
        else
        {
            _chamberA.ClearAndDestroyContents();
            _chamberB.ClearAndDestroyContents();
        }
    }

    public override void PostRemoved()
    {
        base.PostRemoved();
        DrainAllToMap();
        SpawnInstalledAttachmentsToMap();

        if (IsDualTank && pawn?.health?.hediffSet != null)
        {
            Hediff? cavity = pawn.health.hediffSet.GetFirstHediffOfDef(HumanTankerDefOf.HumanTanker_DualTankKidneyCavity);
            if (cavity != null)
            {
                BodyPartRecord? kidneyPart = cavity.Part;
                pawn.health.RemoveHediff(cavity);
                if (kidneyPart != null && !pawn.health.hediffSet.PartIsMissing(kidneyPart))
                {
                    pawn.health.AddHediff(HediffDefOf.MissingBodyPart, kidneyPart);
                }
            }
        }
    }

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Deep.Look(ref _chamberA, "chamberA", this);
        Scribe_Deep.Look(ref _chamberB, "chamberB", _chamberBHolder);
        Scribe_Values.Look(ref _chambersLinked, "chambersLinked", false);
        Scribe_Values.Look(ref _capacityLimitFraction, "capacityLimitFraction", 1f);
        Scribe_Values.Look(ref _hasAutoFeed, "hasAutoFeed", false);
        Scribe_Values.Look(ref _hasRefrigeration, "hasRefrigeration", false);
        Scribe_Values.Look(ref _hasCompressionValve, "hasCompressionValve", false);
        Scribe_Values.Look(ref _hasFermentation, "hasFermentation", false);
        Scribe_Values.Look(ref _fermentationProgressA, "fermentationProgressA", 0f);
        Scribe_Values.Look(ref _fermentationProgressB, "fermentationProgressB", 0f);
        Scribe_Values.Look(ref _occupiedKidneySide, "occupiedKidneySide", null);

        _chamberA ??= new ThingOwner<Thing>(this);
        _chamberB ??= new ThingOwner<Thing>(_chamberBHolder);
        _capacityLimitFraction = Math.Clamp(float.IsFinite(_capacityLimitFraction) ? _capacityLimitFraction : 1f, 0f, 1f);
    }

    public IThingHolder? ParentHolder => pawn;

    public void GetChildHolders(List<IThingHolder> outChildren)
    {
        ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, _chamberA);
        if (IsDualTank)
        {
            outChildren.Add(_chamberBHolder);
        }
    }

    public ThingOwner GetDirectlyHeldThings() => _chamberA;

    public override void Tick()
    {
        base.Tick();
        if (!HasRefrigeration)
        {
            _chamberA.DoTick();
            if (IsDualTank)
            {
                _chamberB.DoTick();
            }
        }

        if (pawn != null && pawn.IsHashIntervalTick(PeriodicCheckIntervalTicks))
        {
            TryProcessAutoFeed();
            TryProcessFermentation(PeriodicCheckIntervalTicks);
        }
    }

    private void SpawnInstalledAttachmentsToMap()
    {
        Map? map = pawn?.MapHeld;
        IntVec3 pos = pawn?.PositionHeld ?? IntVec3.Invalid;
        if (map == null || !pos.IsValid)
        {
            return;
        }

        if (_hasAutoFeed) GenPlace.TryPlaceThing(ThingMaker.MakeThing(HumanTankerDefOf.HumanTanker_AutoFeedModule), pos, map, ThingPlaceMode.Near);
        if (_hasRefrigeration) GenPlace.TryPlaceThing(ThingMaker.MakeThing(HumanTankerDefOf.HumanTanker_RefrigerationUnit), pos, map, ThingPlaceMode.Near);
        if (_hasCompressionValve) GenPlace.TryPlaceThing(ThingMaker.MakeThing(HumanTankerDefOf.HumanTanker_CompressionValve), pos, map, ThingPlaceMode.Near);
        if (_hasFermentation) GenPlace.TryPlaceThing(ThingMaker.MakeThing(HumanTankerDefOf.HumanTanker_FermentationModule), pos, map, ThingPlaceMode.Near);
    }

    private void TryProcessAutoFeed()
    {
        if (pawn?.needs?.food == null)
        {
            return;
        }

        Need_Food food = pawn.needs.food;
        if (!TankAttachmentLogic.ShouldAutoFeed(
                _hasAutoFeed,
                food.CurLevelPercentage,
                HumanTankerMod.Settings.AutoFeedThreshold,
                pawn.Dead))
        {
            return;
        }

        float wanted = TankAttachmentLogic.ComputeAutoFeedNutritionWanted(food.CurLevel, food.MaxLevel);
        if (wanted <= 0.01f)
        {
            return;
        }

        wanted -= ConsumeNutritiousFromChamber(_chamberA, wanted);
        if (IsDualTank && wanted > 0.01f)
        {
            ConsumeNutritiousFromChamber(_chamberB, wanted);
        }
    }

    private float ConsumeNutritiousFromChamber(ThingOwner<Thing> chamber, float nutritionWanted)
    {
        if (pawn?.needs?.food == null || nutritionWanted <= 0f)
        {
            return 0f;
        }

        float gainedTotal = 0f;
        for (int i = chamber.Count - 1; i >= 0 && gainedTotal < nutritionWanted; i--)
        {
            Thing thing = chamber[i];
            if (thing == null || thing.Destroyed || !thing.def.IsIngestible || thing.def.ingestible == null)
            {
                continue;
            }

            float unitNutrition = thing.GetStatValue(StatDefOf.Nutrition);
            if (unitNutrition <= 0f)
            {
                continue;
            }

            float remainingWanted = nutritionWanted - gainedTotal;
            using (TankUtility.EnterAutoFeedScope())
            {
                float gained = thing.Ingested(pawn, remainingWanted);
                if (gained > 0f)
                {
                    pawn.needs.food.CurLevel = MathF.Min(pawn.needs.food.MaxLevel, pawn.needs.food.CurLevel + gained);
                    gainedTotal += gained;
                }
            }

            if (thing.Destroyed || thing.stackCount <= 0)
            {
                chamber.Remove(thing);
            }
        }

        return gainedTotal;
    }

    private void TryProcessFermentation(int elapsedTicks)
    {
        if (!_hasFermentation)
        {
            return;
        }

        ThingDef? wortDef = DefDatabase<ThingDef>.GetNamedSilentFail("Wort");
        ThingDef? beerDef = DefDatabase<ThingDef>.GetNamedSilentFail("Beer");
        if (wortDef == null || beerDef == null)
        {
            return;
        }

        ProcessChamberFermentation(_chamberA, ref _fermentationProgressA, elapsedTicks, wortDef, beerDef);
        if (IsDualTank)
        {
            ProcessChamberFermentation(_chamberB, ref _fermentationProgressB, elapsedTicks, wortDef, beerDef);
        }
    }

    private static void ProcessChamberFermentation(
        ThingOwner<Thing> chamber,
        ref float progress,
        int elapsedTicks,
        ThingDef wortDef,
        ThingDef beerDef)
    {
        int totalWort = 0;
        for (int i = 0; i < chamber.Count; i++)
        {
            if (chamber[i]?.def == wortDef && !chamber[i].Destroyed)
            {
                totalWort += chamber[i].stackCount;
            }
        }

        FermentationStepResult step = TankAttachmentLogic.AdvanceFermentation(
            progress,
            elapsedTicks,
            HumanTankerMod.Settings.FermentationDays,
            hasFermentation: true,
            hasFermentableContent: totalWort > 0);

        progress = step.NewProgress;
        if (!step.Completed || totalWort <= 0)
        {
            return;
        }

        for (int i = chamber.Count - 1; i >= 0; i--)
        {
            if (chamber[i]?.def == wortDef)
            {
                Thing wort = chamber[i];
                chamber.Remove(wort);
                wort.Destroy();
            }
        }

        int remainingBeer = totalWort;
        while (remainingBeer > 0)
        {
            int stackSize = Math.Min(remainingBeer, beerDef.stackLimit);
            Thing beer = ThingMaker.MakeThing(beerDef);
            beer.stackCount = stackSize;
            chamber.TryAdd(beer, canMergeWithExistingStacks: true);
            remainingBeer -= stackSize;
        }
    }

    private static float ComputeContainerLiters(ThingOwner<Thing> container)
    {
        float total = 0f;
        for (int i = 0; i < container.Count; i++)
        {
            Thing thing = container[i];
            if (thing == null || thing.Destroyed || thing.stackCount <= 0)
            {
                continue;
            }

            float unitLiters = TankMath.ComputeUnitLiters(thing.def.BaseMass);
            total += unitLiters * thing.stackCount;
        }

        return total;
    }

    private int TransferToChamber(Thing source, ThingOwner<Thing> chamber, int count)
    {
        int toTake = Math.Min(count, source.stackCount);
        if (toTake <= 0)
        {
            return 0;
        }

        bool wasSpawned = source.Spawned;
        Map? prevMap = source.MapHeld;
        IntVec3 prevPos = source.PositionHeld;
        ThingOwner? prevOwner = source.holdingOwner;

        Thing split = toTake == source.stackCount ? source : source.SplitOff(toTake);
        if (split.Spawned)
        {
            split.DeSpawn();
        }
        else if (split.holdingOwner != null)
        {
            split.holdingOwner.Remove(split);
        }

        int absorbed = chamber.TryAdd(split, toTake, canMergeWithExistingStacks: true);
        if (absorbed < toTake && !split.Destroyed && split.stackCount > 0)
        {
            if (split != source && !source.Destroyed)
            {
                source.TryAbsorbStack(split, respectStackLimit: false);
            }
            else if (prevOwner != null && prevOwner.TryAdd(split, canMergeWithExistingStacks: true))
            {
                // Restored to original ThingOwner
            }
            else if (wasSpawned && prevMap != null && prevPos.IsValid)
            {
                GenPlace.TryPlaceThing(split, prevPos, prevMap, ThingPlaceMode.Near);
            }
            else if (pawn?.MapHeld != null && pawn.PositionHeld.IsValid)
            {
                GenPlace.TryPlaceThing(split, pawn.PositionHeld, pawn.MapHeld, ThingPlaceMode.Near);
            }
        }

        return absorbed;
    }

    private sealed class ChamberChildHolder : IThingHolder
    {
        private readonly Hediff_HumanTank _owner;

        public ChamberChildHolder(Hediff_HumanTank owner)
        {
            _owner = owner;
        }

        public IThingHolder ParentHolder => _owner;

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, _owner._chamberB);
        }

        public ThingOwner GetDirectlyHeldThings() => _owner._chamberB;
    }
}
