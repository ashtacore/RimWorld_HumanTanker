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

    private bool _chambersLinked;
    private float _capacityLimitFraction = 1f;
    private bool _hasAutoFeed;
    private bool _hasRefrigeration;
    private bool _hasCompressionValve;
    private bool _hasFermentation;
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

    public override string LabelInBrackets =>
        $"{StoredLiters:F1}/{TotalCapacityLiters:F1} L ({FillFraction * 100f:F0}%)";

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
