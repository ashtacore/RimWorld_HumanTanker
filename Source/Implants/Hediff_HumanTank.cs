using System;
using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Integrations;
using HumanTanker.Mod;
using HumanTanker.Rendering;
using HumanTanker.Storage;
using RimWorld;
using Verse;

namespace HumanTanker.Implants;

public sealed class Hediff_HumanTank : Hediff_AddedPart, IThingHolder, IStoreSettingsParent
{
    private ThingOwner<Thing> _chamberA;
    private ThingOwner<Thing> _chamberB;
    private readonly ChamberChildHolder _chamberBHolder;
    private StorageSettings _storeSettingsA;
    private StorageSettings _storeSettingsB;

    private const int PeriodicCheckIntervalTicks = 250;

    private bool _chambersLinked;
    private float _capacityLimitFraction = 1f;
    private bool? _allowPullFromRefrigeratedNetOverride;
    private bool _hasAutoFeed;
    private bool _hasRefrigeration;
    private bool _hasCompressionValve;
    private bool _hasFermentation;
    private bool _hasMultiFeeder;
    private float _fermentationProgressA;
    private float _fermentationProgressB;
    private KidneySide? _occupiedKidneySide;

    // In-memory registry of external feeder pawn IDs currently claiming a port on this tank
    private readonly HashSet<int> _activeExternalFeederIds = new();

    // Subset of external feeders currently adjacent and actively drawing via hose (waitFeed toil)
    private readonly HashSet<int> _engagedExternalFeederIds = new();
    private int _lastExternalFeederPruneTick = -9999;
    private const int ExternalFeederPruneIntervalTicks = 30;

    // Fast O(1) static index of tanker pawn IDs with at least one engaged external feeder,
    // allowing Pawn_PathFollower.PatherTick and Pawn_JobTracker.DetermineNextJob hooks to bail out in 1 branch.
    private static readonly HashSet<int> EngagedTankerPawnIds = new();
    private static Game? _engagedRegistryGame;

    public Hediff_HumanTank()
    {
        _chamberA = new ThingOwner<Thing>(this);
        _chamberBHolder = new ChamberChildHolder(this);
        _chamberB = new ThingOwner<Thing>(_chamberBHolder);
        _storeSettingsA = CreateDefaultStorageSettings();
        _storeSettingsB = CreateDefaultStorageSettings();
    }

    public bool StorageTabVisible => pawn != null && !pawn.Dead;

    public StorageSettings GetStoreSettings() => _storeSettingsA;

    public StorageSettings GetParentStoreSettings() => LiquidCatalog.ParentSettings;

    public void Notify_SettingsChanged()
    {
    }

    public StorageSettings GetStoreSettingsForChamber(int chamberIndex)
    {
        return IsDualTank && !ChambersLinked && chamberIndex == 1
            ? _storeSettingsB
            : _storeSettingsA;
    }

    public bool? AllowPullFromRefrigeratedNetOverride
    {
        get => _allowPullFromRefrigeratedNetOverride;
        set => _allowPullFromRefrigeratedNetOverride = value;
    }

    public bool EffectiveAllowPullFromRefrigeratedNet =>
        _allowPullFromRefrigeratedNetOverride ?? _hasRefrigeration;

    public bool CanPullFromRefrigeratedPipeNet(bool isOnDemandForImmediateDispense)
    {
        return LiquidFilterRules.CanPullFromRefrigeratedPipeNet(
            _hasRefrigeration,
            _allowPullFromRefrigeratedNetOverride,
            isOnDemandForImmediateDispense);
    }

    public bool AllowsLiquid(ThingDef? def)
    {
        if (def == null || !LiquidCatalog.IsStorableLiquid(def))
        {
            return false;
        }

        if (_storeSettingsA.AllowedToAccept(def))
        {
            return true;
        }

        return IsDualTank && !ChambersLinked && _storeSettingsB.AllowedToAccept(def);
    }

    public bool AllowsLiquid(Thing? thing)
    {
        if (thing == null || thing.Destroyed || !LiquidCatalog.IsStorableLiquid(thing.def))
        {
            return false;
        }

        if (_storeSettingsA.AllowedToAccept(thing))
        {
            return true;
        }

        return IsDualTank && !ChambersLinked && _storeSettingsB.AllowedToAccept(thing);
    }

    public StoragePriority Priority => _storeSettingsA.Priority;

    public StoragePriority GetEffectivePriorityForDef(ThingDef? def)
    {
        if (def == null)
        {
            return StoragePriority.Unstored;
        }

        return ResolveEffectivePriorityFromPlan(PlanInsertionForDef(def, 1));
    }

    public StoragePriority GetEffectivePriorityForThing(Thing? thing)
    {
        if (thing == null || thing.Destroyed)
        {
            return StoragePriority.Unstored;
        }

        return ResolveEffectivePriorityFromPlan(PlanInsertionForThing(thing, 1));
    }

    private StoragePriority ResolveEffectivePriorityFromPlan(TankAllocationPlan plan)
    {
        if (plan.TotalAdded <= 0)
        {
            return StoragePriority.Unstored;
        }

        if (!IsDualTank || ChambersLinked)
        {
            return _storeSettingsA.Priority;
        }

        if (plan.AddToChamberA > 0 && plan.AddToChamberB > 0)
        {
            return _storeSettingsA.Priority >= _storeSettingsB.Priority
                ? _storeSettingsA.Priority
                : _storeSettingsB.Priority;
        }

        return plan.AddToChamberB > 0 ? _storeSettingsB.Priority : _storeSettingsA.Priority;
    }

    private TankAllocationPlan PlanInsertionForDef(ThingDef def, int requestedCount)
    {
        bool isLiquid = LiquidCatalog.IsStorableLiquid(def);
        bool aAllowed = isLiquid && _storeSettingsA.AllowedToAccept(def);
        bool bAllowed = IsDualTank && !ChambersLinked && isLiquid && _storeSettingsB.AllowedToAccept(def);
        return PlanInsertionCore(def, requestedCount, aAllowed, bAllowed);
    }

    private TankAllocationPlan PlanInsertionForThing(Thing thing, int requestedCount)
    {
        bool isLiquid = LiquidCatalog.IsStorableLiquid(thing.def);
        bool aAllowed = isLiquid && _storeSettingsA.AllowedToAccept(thing);
        bool bAllowed = IsDualTank && !ChambersLinked && isLiquid && _storeSettingsB.AllowedToAccept(thing);
        return PlanInsertionCore(thing.def, requestedCount, aAllowed, bAllowed);
    }

    private TankAllocationPlan PlanInsertionCore(ThingDef def, int requestedCount, bool aAllowed, bool bAllowed)
    {
        bool preferB = IsDualTank && !ChambersLinked && _storeSettingsB.Priority > _storeSettingsA.Priority;

        return DualTankAllocator.PlanInsertion(
            IsDualTank,
            ChambersLinked,
            TotalCapacityLiters,
            CapacityLimitFraction,
            def.defName,
            def.BaseMass,
            requestedCount,
            ChamberALiquidDef?.defName,
            StoredLitersA,
            ChamberBLiquidDef?.defName,
            StoredLitersB,
            chamberAAllowed: aAllowed,
            chamberBAllowed: bAllowed,
            preferChamberBWhenBothEmpty: preferB);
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

    public bool HasMultiFeeder
    {
        get => _hasMultiFeeder;
        set => _hasMultiFeeder = value;
    }

    private static void EnsureEngagedRegistryGame()
    {
        Game? current = Current.Game;
        if (!ReferenceEquals(_engagedRegistryGame, current))
        {
            EngagedTankerPawnIds.Clear();
            _engagedRegistryGame = current;
        }
    }

    public static bool HasAnyEngagedExternalFeeders
    {
        get
        {
            EnsureEngagedRegistryGame();
            return EngagedTankerPawnIds.Count > 0;
        }
    }

    public static bool IsTankerPawnEngaged(int tankerPawnId)
    {
        EnsureEngagedRegistryGame();
        return EngagedTankerPawnIds.Contains(tankerPawnId);
    }

    public static void ClearTankerEngaged(int tankerPawnId)
    {
        EnsureEngagedRegistryGame();
        EngagedTankerPawnIds.Remove(tankerPawnId);
    }

    public int ActiveExternalFeederCount
    {
        get
        {
            PruneStaleExternalFeeders(force: false);
            return _activeExternalFeederIds.Count;
        }
    }

    public int EngagedExternalFeederCount
    {
        get
        {
            PruneStaleExternalFeeders(force: false);
            return _engagedExternalFeederIds.Count;
        }
    }

    public bool IsTankerUsingOwnTankOrWorking()
    {
        JobDef? cur = pawn?.CurJobDef;
        if (cur == null)
        {
            return false;
        }

        return cur != JobDefOf.Wait
            && cur != JobDefOf.Wait_Wander
            && cur != JobDefOf.GotoWander
            && cur != JobDefOf.LayDown
            && cur != JobDefOf.Wait_MaintainPosture;
    }

    public bool CanAcceptExternalFeeder(Pawn? feeder, bool forcePrune = false)
    {
        if (feeder == null || pawn == null || feeder == pawn)
        {
            return false;
        }

        PruneStaleExternalFeeders(force: forcePrune);
        bool alreadyClaimed = _activeExternalFeederIds.Contains(feeder.thingIDNumber);
        return DirectTankFeedRules.CanClaimFeederPort(
            hasMultiFeeder: _hasMultiFeeder,
            tankerUsingOwnTankOrWorking: IsTankerUsingOwnTankOrWorking(),
            currentExternalFeederCount: _activeExternalFeederIds.Count,
            alreadyClaimedByFeeder: alreadyClaimed);
    }

    public bool TryClaimFeederPort(Pawn? feeder)
    {
        if (!CanAcceptExternalFeeder(feeder, forcePrune: true) || feeder == null)
        {
            return false;
        }

        _activeExternalFeederIds.Add(feeder.thingIDNumber);
        return true;
    }

    public void MarkFeederEngaged(int feederPawnId)
    {
        _activeExternalFeederIds.Add(feederPawnId);
        _engagedExternalFeederIds.Add(feederPawnId);
        if (pawn != null)
        {
            EnsureEngagedRegistryGame();
            EngagedTankerPawnIds.Add(pawn.thingIDNumber);
        }
    }

    public void UnmarkFeederEngaged(int feederPawnId)
    {
        _engagedExternalFeederIds.Remove(feederPawnId);
        SyncEngagedTankerRegistry();
    }

    public void ReclaimFeederPortOnLoad(int feederPawnId, bool engaged)
    {
        _activeExternalFeederIds.Add(feederPawnId);
        if (engaged)
        {
            MarkFeederEngaged(feederPawnId);
        }
    }

    public void ReleaseFeederPort(int feederPawnId)
    {
        _activeExternalFeederIds.Remove(feederPawnId);
        _engagedExternalFeederIds.Remove(feederPawnId);
        SyncEngagedTankerRegistry();
    }

    private void SyncEngagedTankerRegistry()
    {
        if (pawn == null)
        {
            return;
        }

        EnsureEngagedRegistryGame();
        if (_engagedExternalFeederIds.Count > 0)
        {
            EngagedTankerPawnIds.Add(pawn.thingIDNumber);
        }
        else
        {
            EngagedTankerPawnIds.Remove(pawn.thingIDNumber);
        }
    }

    private void PruneStaleExternalFeeders(bool force)
    {
        if (_activeExternalFeederIds.Count == 0 && _engagedExternalFeederIds.Count == 0)
        {
            return;
        }

        int nowTick = Find.TickManager?.TicksGame ?? 0;
        if (!force && Find.TickManager != null && nowTick - _lastExternalFeederPruneTick < ExternalFeederPruneIntervalTicks && nowTick >= _lastExternalFeederPruneTick)
        {
            return;
        }

        _lastExternalFeederPruneTick = nowTick;

        Map? map = pawn?.MapHeld;
        if (map == null)
        {
            _activeExternalFeederIds.Clear();
            _engagedExternalFeederIds.Clear();
            SyncEngagedTankerRegistry();
            return;
        }

        IReadOnlyList<Pawn> spawned = map.mapPawns.AllPawnsSpawned;
        List<int>? stale = null;
        foreach (int feederId in _activeExternalFeederIds)
        {
            bool stillActive = false;
            for (int i = 0; i < spawned.Count; i++)
            {
                Pawn candidate = spawned[i];
                if (candidate != null
                    && candidate.thingIDNumber == feederId
                    && !candidate.Dead
                    && candidate.CurJob != null
                    && candidate.CurJob.def?.defName == "HumanTanker_FeedFromTanker"
                    && candidate.CurJob.targetA.Thing == pawn)
                {
                    stillActive = true;
                    break;
                }
            }

            if (!stillActive)
            {
                stale ??= new List<int>(2);
                stale.Add(feederId);
            }
        }

        if (stale != null)
        {
            for (int i = 0; i < stale.Count; i++)
            {
                _activeExternalFeederIds.Remove(stale[i]);
                _engagedExternalFeederIds.Remove(stale[i]);
            }
        }

        SyncEngagedTankerRegistry();
    }

    public Thing? FindEdibleNutritiousSampleFor(Pawn eater, Pawn? getter, bool careIfNotAcceptableForTitle = false)
    {
        if (eater == null || eater.Dead)
        {
            return null;
        }

        Thing? best = null;
        float bestOptimality = float.NegativeInfinity;
        FindBestEdibleInChamber(_chamberA, eater, getter, careIfNotAcceptableForTitle, ref best, ref bestOptimality);
        if (IsDualTank)
        {
            FindBestEdibleInChamber(_chamberB, eater, getter, careIfNotAcceptableForTitle, ref best, ref bestOptimality);
        }

        return best;
    }

    public float TryConsumeDirectFeedFor(Pawn eater, Pawn? getter, float nutritionWanted, bool careIfNotAcceptableForTitle = false)
    {
        if (eater?.needs?.food == null || eater.Dead || nutritionWanted <= 0f)
        {
            return 0f;
        }

        float gained = 0f;
        // Prefer consuming from whichever chamber holds the highest-optimality edible food first.
        Thing? bestFirst = FindEdibleNutritiousSampleFor(eater, getter, careIfNotAcceptableForTitle);
        bool preferBFirst = IsDualTank && bestFirst != null && _chamberB.Contains(bestFirst);
        if (preferBFirst)
        {
            gained += ConsumeDirectFeedFromChamber(_chamberB, eater, getter, nutritionWanted, careIfNotAcceptableForTitle);
            if (gained < nutritionWanted - 0.01f)
            {
                gained += ConsumeDirectFeedFromChamber(_chamberA, eater, getter, nutritionWanted - gained, careIfNotAcceptableForTitle);
            }
        }
        else
        {
            gained += ConsumeDirectFeedFromChamber(_chamberA, eater, getter, nutritionWanted, careIfNotAcceptableForTitle);
            if (IsDualTank && gained < nutritionWanted - 0.01f)
            {
                gained += ConsumeDirectFeedFromChamber(_chamberB, eater, getter, nutritionWanted - gained, careIfNotAcceptableForTitle);
            }
        }

        return gained;
    }

    private static void FindBestEdibleInChamber(
        ThingOwner<Thing> chamber,
        Pawn eater,
        Pawn? getter,
        bool careIfNotAcceptableForTitle,
        ref Thing? best,
        ref float bestOptimality)
    {
        for (int i = chamber.Count - 1; i >= 0; i--)
        {
            Thing thing = chamber[i];
            if (thing == null || thing.Destroyed || thing.stackCount <= 0 || thing.def.ingestible == null)
            {
                continue;
            }

            bool isHemogen = string.Equals(thing.def.defName, "HemogenPack", StringComparison.Ordinal);
            bool isNeverForNutrition = thing.def.ingestible.preferability == FoodPreferability.NeverForNutrition;
            float unitNutrition = thing.GetStatValue(StatDefOf.Nutrition);
            bool willEat = FoodUtility.WillEat(eater, thing, getter, careIfNotAcceptableForTitle: careIfNotAcceptableForTitle);

            if (!TankAttachmentLogic.IsEligibleForAutoFeedFood(
                    thing.IngestibleNow,
                    thing.def.IsDrug,
                    isNeverForNutrition,
                    isHemogen,
                    unitNutrition,
                    willEat))
            {
                continue;
            }

            float opt = FoodUtility.FoodOptimality(eater, thing, thing.def, dist: 0f, takingToInventory: false);
            if (best == null || opt > bestOptimality)
            {
                best = thing;
                bestOptimality = opt;
            }
        }
    }

    private static float ConsumeDirectFeedFromChamber(
        ThingOwner<Thing> chamber,
        Pawn eater,
        Pawn? getter,
        float nutritionWanted,
        bool careIfNotAcceptableForTitle)
    {
        if (eater.needs?.food == null || nutritionWanted <= 0f)
        {
            return 0f;
        }

        float gainedTotal = 0f;
        for (int i = chamber.Count - 1; i >= 0 && gainedTotal < nutritionWanted - 0.01f; i--)
        {
            Thing thing = chamber[i];
            if (thing == null || thing.Destroyed || thing.stackCount <= 0 || thing.def.ingestible == null)
            {
                continue;
            }

            bool isHemogen = string.Equals(thing.def.defName, "HemogenPack", StringComparison.Ordinal);
            bool isNeverForNutrition = thing.def.ingestible.preferability == FoodPreferability.NeverForNutrition;
            float unitNutrition = thing.GetStatValue(StatDefOf.Nutrition);
            bool willEat = FoodUtility.WillEat(eater, thing, getter, careIfNotAcceptableForTitle: careIfNotAcceptableForTitle);

            if (!TankAttachmentLogic.IsEligibleForAutoFeedFood(
                    thing.IngestibleNow,
                    thing.def.IsDrug,
                    isNeverForNutrition,
                    isHemogen,
                    unitNutrition,
                    willEat))
            {
                continue;
            }

            float remainingWanted = nutritionWanted - gainedTotal;
            float gained = thing.Ingested(eater, remainingWanted);
            if (gained > 0f)
            {
                eater.needs.food.CurLevel = MathF.Min(eater.needs.food.MaxLevel, eater.needs.food.CurLevel + gained);
                eater.records?.AddTo(RecordDefOf.NutritionEaten, gained);
                gainedTotal += gained;
            }

            if (thing.Destroyed || thing.stackCount <= 0)
            {
                chamber.Remove(thing);
            }
        }

        return gainedTotal;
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

    public float RemainingEffectiveCapacityLiters => MathF.Max(0f, EffectiveCapacityLiters - StoredLiters);

    public float FillFraction => TankMath.ComputeFillFraction(StoredLiters, TotalCapacityLiters);

    public int EstimateCanAddCount(ThingDef? def, int requestedCount)
    {
        if (def == null || requestedCount <= 0)
        {
            return 0;
        }

        return PlanInsertionForDef(def, requestedCount).TotalAdded;
    }

    public int EstimateCanAddCount(Thing? thing, int requestedCount)
    {
        if (thing == null || thing.Destroyed || requestedCount <= 0)
        {
            return 0;
        }

        return PlanInsertionForThing(thing, requestedCount).TotalAdded;
    }

    public int CountStored(ThingDef? def, bool allowRotten = true)
    {
        if (def == null)
        {
            return 0;
        }

        int total = CountDefInChamber(_chamberA, def, allowRotten);
        if (IsDualTank)
        {
            total += CountDefInChamber(_chamberB, def, allowRotten);
        }

        return total;
    }

    public bool HasStoredSampleAcceptedBy(ThingDef? def, StorageSettings? destinationSettings, bool allowRotten = true)
    {
        if (def == null || destinationSettings == null)
        {
            return false;
        }

        return CountExtractableForPriority(def, destinationSettings.Priority, destinationSettings, allowRotten) > 0;
    }

    public ThingDef? FindFirstMatchingFuelDef(ThingFilter? fuelFilter)
    {
        if (fuelFilter == null)
        {
            return null;
        }

        if (ChamberALiquidDef != null && fuelFilter.Allows(ChamberALiquidDef))
        {
            return ChamberALiquidDef;
        }

        if (IsDualTank && ChamberBLiquidDef != null && fuelFilter.Allows(ChamberBLiquidDef))
        {
            return ChamberBLiquidDef;
        }

        return null;
    }

    public ThingDef? GetFirstDispenseCandidateDef(Map? map, IntVec3 cell)
    {
        if (map == null || !cell.IsValid)
        {
            return null;
        }

        SlotGroup? slotGroup = cell.GetSlotGroup(map);
        StorageSettings? destSettings = slotGroup?.Settings;
        ThingDef? foundA = FindFirstDispenseCandidateInChamber(_chamberA, 0, destSettings);
        if (foundA != null)
        {
            return foundA;
        }

        return IsDualTank ? FindFirstDispenseCandidateInChamber(_chamberB, 1, destSettings) : null;
    }

    private ThingDef? FindFirstDispenseCandidateInChamber(ThingOwner<Thing> chamber, int chamberIndex, StorageSettings? destSettings)
    {
        for (int i = 0; i < chamber.Count; i++)
        {
            Thing thing = chamber[i];
            if (thing == null || thing.Destroyed || thing.stackCount <= 0)
            {
                continue;
            }

            if (destSettings == null
                || IsThingExtractableForDestination(thing, chamberIndex, thing.def, destSettings.Priority, destSettings, allowRotten: true))
            {
                return thing.def;
            }
        }

        return null;
    }

    public bool TryExtractLiquid(ThingDef def, int count, out Thing? extracted, bool allowRotten = true)
    {
        extracted = null;
        if (def == null || count <= 0)
        {
            return false;
        }

        if (TryExtractFromChamber(_chamberA, def, count, out extracted, allowRotten: allowRotten))
        {
            return true;
        }

        if (IsDualTank && TryExtractFromChamber(_chamberB, def, count, out extracted, allowRotten: allowRotten))
        {
            return true;
        }

        return false;
    }

    public int CountExtractableForPriority(
        ThingDef? def,
        StoragePriority destinationPriority,
        StorageSettings? destinationSettings = null,
        bool allowRotten = true)
    {
        if (def == null)
        {
            return 0;
        }

        int total = CountExtractableInChamber(_chamberA, 0, def, destinationPriority, destinationSettings, allowRotten);
        if (IsDualTank)
        {
            total += CountExtractableInChamber(_chamberB, 1, def, destinationPriority, destinationSettings, allowRotten);
        }

        return total;
    }

    public bool TryExtractLiquidForDestinationPriority(
        ThingDef def,
        int count,
        StoragePriority destinationPriority,
        out Thing? extracted,
        StorageSettings? destinationSettings = null,
        bool allowRotten = true)
    {
        extracted = null;
        if (def == null || count <= 0)
        {
            return false;
        }

        bool canA = TryGetLowestMatchingChamberPriority(_chamberA, 0, def, destinationPriority, destinationSettings, allowRotten, out StoragePriority prioA);

        if (!IsDualTank)
        {
            return canA && TryExtractMatchingFromChamber(_chamberA, 0, def, count, destinationPriority, destinationSettings, allowRotten, out extracted);
        }

        bool canB = TryGetLowestMatchingChamberPriority(_chamberB, 1, def, destinationPriority, destinationSettings, allowRotten, out StoragePriority prioB);

        if (canA && canB)
        {
            // Drain the lower-priority (or disallowed/rotten) chamber first to avoid thrashing
            return prioB < prioA
                ? TryExtractMatchingFromChamber(_chamberB, 1, def, count, destinationPriority, destinationSettings, allowRotten, out extracted)
                : TryExtractMatchingFromChamber(_chamberA, 0, def, count, destinationPriority, destinationSettings, allowRotten, out extracted);
        }

        if (canA)
        {
            return TryExtractMatchingFromChamber(_chamberA, 0, def, count, destinationPriority, destinationSettings, allowRotten, out extracted);
        }

        if (canB)
        {
            return TryExtractMatchingFromChamber(_chamberB, 1, def, count, destinationPriority, destinationSettings, allowRotten, out extracted);
        }

        return false;
    }

    private StoragePriority GetChamberEffectivePriority(int chamberIndex, Thing thing)
    {
        StorageSettings settings = GetStoreSettingsForChamber(chamberIndex);
        return settings.AllowedToAccept(thing) ? settings.Priority : StoragePriority.Unstored;
    }

    private bool IsThingExtractableForDestination(
        Thing thing,
        int chamberIndex,
        ThingDef def,
        StoragePriority destinationPriority,
        StorageSettings? destinationSettings,
        bool allowRotten)
    {
        if (thing == null || thing.Destroyed || thing.stackCount <= 0 || thing.def != def)
        {
            return false;
        }

        if (!allowRotten && RottableUtility.GetRotStage(thing) != RotStage.Fresh)
        {
            return false;
        }

        if (GetChamberEffectivePriority(chamberIndex, thing) >= destinationPriority)
        {
            return false;
        }

        return destinationSettings == null || destinationSettings.AllowedToAccept(thing);
    }

    private int CountExtractableInChamber(
        ThingOwner<Thing> chamber,
        int chamberIndex,
        ThingDef def,
        StoragePriority destinationPriority,
        StorageSettings? destinationSettings,
        bool allowRotten)
    {
        int total = 0;
        for (int i = 0; i < chamber.Count; i++)
        {
            Thing thing = chamber[i];
            if (IsThingExtractableForDestination(thing, chamberIndex, def, destinationPriority, destinationSettings, allowRotten))
            {
                total += thing.stackCount;
            }
        }

        return total;
    }

    private bool TryGetLowestMatchingChamberPriority(
        ThingOwner<Thing> chamber,
        int chamberIndex,
        ThingDef def,
        StoragePriority destinationPriority,
        StorageSettings? destinationSettings,
        bool allowRotten,
        out StoragePriority lowestPriority)
    {
        bool found = false;
        lowestPriority = StoragePriority.Critical;
        for (int i = 0; i < chamber.Count; i++)
        {
            Thing thing = chamber[i];
            if (!IsThingExtractableForDestination(thing, chamberIndex, def, destinationPriority, destinationSettings, allowRotten))
            {
                continue;
            }

            StoragePriority prio = GetChamberEffectivePriority(chamberIndex, thing);
            if (!found || prio < lowestPriority)
            {
                lowestPriority = prio;
                found = true;
            }
        }

        return found;
    }

    private bool TryExtractMatchingFromChamber(
        ThingOwner<Thing> chamber,
        int chamberIndex,
        ThingDef def,
        int count,
        StoragePriority destinationPriority,
        StorageSettings? destinationSettings,
        bool allowRotten,
        out Thing? extracted)
    {
        extracted = null;
        int bestIndex = -1;
        StoragePriority bestPriority = StoragePriority.Critical;

        for (int i = chamber.Count - 1; i >= 0; i--)
        {
            Thing thing = chamber[i];
            if (!IsThingExtractableForDestination(thing, chamberIndex, def, destinationPriority, destinationSettings, allowRotten))
            {
                continue;
            }

            StoragePriority prio = GetChamberEffectivePriority(chamberIndex, thing);
            if (bestIndex < 0 || prio < bestPriority)
            {
                bestIndex = i;
                bestPriority = prio;
                if (bestPriority == StoragePriority.Unstored)
                {
                    break;
                }
            }
        }

        if (bestIndex < 0)
        {
            return false;
        }

        Thing selected = chamber[bestIndex];
        int toTake = Math.Min(count, selected.stackCount);
        if (toTake == selected.stackCount)
        {
            chamber.Remove(selected);
            extracted = selected;
        }
        else
        {
            extracted = selected.SplitOff(toTake);
        }

        return true;
    }

    private static bool TryExtractFromChamber(ThingOwner<Thing> chamber, ThingDef def, int count, out Thing? extracted, bool allowRotten = true)
    {
        extracted = null;
        for (int i = chamber.Count - 1; i >= 0; i--)
        {
            Thing thing = chamber[i];
            if (thing == null || thing.Destroyed || thing.def != def || thing.stackCount <= 0)
            {
                continue;
            }

            if (!allowRotten && RottableUtility.GetRotStage(thing) != RotStage.Fresh)
            {
                continue;
            }

            int toTake = Math.Min(count, thing.stackCount);
            if (toTake == thing.stackCount)
            {
                chamber.Remove(thing);
                extracted = thing;
            }
            else
            {
                extracted = thing.SplitOff(toTake);
            }

            return true;
        }

        return false;
    }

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
        TankAttachmentKind.MultiFeeder => _hasMultiFeeder,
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
            case TankAttachmentKind.MultiFeeder:
                _hasMultiFeeder = enabled;
                break;
        }
    }

    public override string LabelInBrackets =>
        $"{StoredLiters:F1}/{TotalCapacityLiters:F1} L ({FillFraction * 100f:F0}%)";

    public override string TipStringExtra
    {
        get
        {
            List<string> mods = new(5);
            if (_hasAutoFeed) mods.Add("Auto-Feed");
            if (_hasRefrigeration) mods.Add("Refrigerated");
            if (_hasCompressionValve) mods.Add("Compressed");
            if (_hasFermentation) mods.Add("Fermentation");
            if (_hasMultiFeeder) mods.Add("Multi-Feeder");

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

        TankAllocationPlan plan = PlanInsertionForThing(source, source.stackCount);

        if (plan.TotalAdded <= 0)
        {
            return 0;
        }

        int added = 0;
        bool isFermentable = FermentationCatalog.IsFermentable(source.def);
        if (plan.AddToChamberA > 0)
        {
            int existingFermentableA = isFermentable ? CountDefInChamber(_chamberA, source.def) : 0;
            int addedA = TransferToChamber(source, _chamberA, plan.AddToChamberA);
            if (isFermentable && addedA > 0)
            {
                _fermentationProgressA = TankAttachmentLogic.DiluteFermentationProgress(_fermentationProgressA, existingFermentableA, addedA);
            }

            added += addedA;
        }

        if (plan.AddToChamberB > 0 && !source.Destroyed && source.stackCount > 0)
        {
            int existingFermentableB = isFermentable ? CountDefInChamber(_chamberB, source.def) : 0;
            int addedB = TransferToChamber(source, _chamberB, plan.AddToChamberB);
            if (isFermentable && addedB > 0)
            {
                _fermentationProgressB = TankAttachmentLogic.DiluteFermentationProgress(_fermentationProgressB, existingFermentableB, addedB);
            }

            added += addedB;
        }

        return added;
    }

    public void DrainAllToMap()
    {
        VentChamber(VentTarget.Both, spawnFuelFilth: false, allowDestroyIfUnspawned: true);
    }

    public void DestroyContentsAndAttachmentsForDetonation()
    {
        _chamberA.ClearAndDestroyContents();
        _chamberB.ClearAndDestroyContents();
        _hasAutoFeed = false;
        _hasRefrigeration = false;
        _hasCompressionValve = false;
        _hasFermentation = false;
        _hasMultiFeeder = false;
        _fermentationProgressA = 0f;
        _fermentationProgressB = 0f;
        _activeExternalFeederIds.Clear();
    }

    public void VentChamber(VentTarget target, bool spawnFuelFilth = true, bool allowDestroyIfUnspawned = false)
    {
        Map? map = pawn?.MapHeld;
        IntVec3 pos = pawn?.PositionHeld ?? IntVec3.Invalid;
        if ((map == null || !pos.IsValid) && !allowDestroyIfUnspawned)
        {
            return;
        }

        bool ventedChemfuel = false;

        if (target is VentTarget.ChamberA or VentTarget.Both)
        {
            bool wasChemfuelA = ChamberALiquidDef != null && string.Equals(ChamberALiquidDef.defName, "Chemfuel", StringComparison.Ordinal);
            int beforeA = _chamberA.Count;
            DropOrClearChamber(_chamberA, map, pos);
            if (_chamberA.Count < beforeA)
            {
                if (wasChemfuelA) ventedChemfuel = true;
                if (_chamberA.Count == 0) _fermentationProgressA = 0f;
            }
        }

        if (target is VentTarget.ChamberB or VentTarget.Both)
        {
            bool wasChemfuelB = ChamberBLiquidDef != null && string.Equals(ChamberBLiquidDef.defName, "Chemfuel", StringComparison.Ordinal);
            int beforeB = _chamberB.Count;
            DropOrClearChamber(_chamberB, map, pos);
            if (_chamberB.Count < beforeB)
            {
                if (wasChemfuelB) ventedChemfuel = true;
                if (_chamberB.Count == 0) _fermentationProgressB = 0f;
            }
        }

        if (spawnFuelFilth && ventedChemfuel && map != null && pos.IsValid)
        {
            ThingDef? fuelFilth = DefDatabase<ThingDef>.GetNamedSilentFail("Filth_Fuel");
            if (fuelFilth != null)
            {
                FilthMaker.TryMakeFilth(pos, map, fuelFilth);
            }
        }
    }

    private static void DropOrClearChamber(ThingOwner<Thing> chamber, Map? map, IntVec3 pos)
    {
        if (map != null && pos.IsValid)
        {
            chamber.TryDropAll(pos, map, ThingPlaceMode.Near);
        }
        else
        {
            chamber.ClearAndDestroyContents();
        }
    }

    private bool CanEmergencyVentNow()
    {
        if (pawn == null)
        {
            return false;
        }

        bool securePlayerControl = pawn.IsColonistPlayerControlled
            || (pawn.IsPrisonerOfColony
                && !PrisonBreakUtility.IsPrisonBreaking(pawn)
                && !pawn.InMentalState
                && !pawn.HostileTo(Faction.OfPlayer));

        return LivingVatRules.CanEmergencyVent(securePlayerControl, pawn.Dead, pawn.Spawned, StoredLiters > 0f);
    }

    public override IEnumerable<Gizmo> GetGizmos()
    {
        foreach (Gizmo g in base.GetGizmos())
        {
            yield return g;
        }

        if (!CanEmergencyVentNow())
        {
            yield break;
        }

        yield return new Command_Action
        {
            defaultLabel = "Vent tank",
            defaultDesc = "Rapidly dump stored liquid from the internal tank onto the floor.",
            icon = HumanTankerTextures.VentGizmoIcon,
            action = () =>
            {
                if (!CanEmergencyVentNow())
                {
                    return;
                }

                bool hasA = _chamberA.Count > 0;
                bool hasB = IsDualTank && _chamberB.Count > 0;
                bool separateFluids = hasA && hasB && (!ChambersLinked || ChamberALiquidDef != ChamberBLiquidDef);
                if (IsDualTank && separateFluids)
                {
                    List<FloatMenuOption> options =
                    [
                        new FloatMenuOption($"Vent Chamber A ({ChamberALiquidDef?.LabelCap ?? "Empty"})", () =>
                        {
                            if (CanEmergencyVentNow()) VentChamber(VentTarget.ChamberA);
                        }),
                        new FloatMenuOption($"Vent Chamber B ({ChamberBLiquidDef?.LabelCap ?? "Empty"})", () =>
                        {
                            if (CanEmergencyVentNow()) VentChamber(VentTarget.ChamberB);
                        }),
                        new FloatMenuOption("Vent both chambers", () =>
                        {
                            if (CanEmergencyVentNow()) VentChamber(VentTarget.Both);
                        })
                    ];
                    Find.WindowStack.Add(new FloatMenu(options));
                }
                else
                {
                    VentChamber(VentTarget.Both);
                }
            }
        };
    }

    public override void Notify_SurgicallyRemoved(Pawn surgeon)
    {
        base.Notify_SurgicallyRemoved(surgeon);
        SpawnInstalledAttachmentsToMap();
    }

    public override void Notify_SurgicallyReplaced(Pawn surgeon)
    {
        base.Notify_SurgicallyReplaced(surgeon);
        SpawnInstalledAttachmentsToMap();
    }

    private bool _deferDrainOnRemoval;
    private bool _isRemoved;

    public bool IsRemoved => _isRemoved;

    public bool DeferDrainOnRemoval
    {
        get => _deferDrainOnRemoval;
        set => _deferDrainOnRemoval = value;
    }

    public override void PostAdd(DamageInfo? dinfo)
    {
        base.PostAdd(dinfo);
        _isRemoved = false;
        TankUtility.RegisterTank(this);
    }

    public override void PostRemoved()
    {
        _isRemoved = true;
        TankUtility.UnregisterTank(this);
        _activeExternalFeederIds.Clear();
        _engagedExternalFeederIds.Clear();
        SyncEngagedTankerRegistry();

        base.PostRemoved();
        if (!_deferDrainOnRemoval)
        {
            DrainAllToMap();
        }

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
        Scribe_Deep.Look(ref _storeSettingsA, "storeSettingsA", this);
        Scribe_Deep.Look(ref _storeSettingsB, "storeSettingsB", this);
        Scribe_Values.Look(ref _chambersLinked, "chambersLinked", false);
        Scribe_Values.Look(ref _capacityLimitFraction, "capacityLimitFraction", 1f);
        Scribe_Values.Look(ref _allowPullFromRefrigeratedNetOverride, "allowPullFromRefrigeratedNetOverride", null);
        Scribe_Values.Look(ref _hasAutoFeed, "hasAutoFeed", false);
        Scribe_Values.Look(ref _hasRefrigeration, "hasRefrigeration", false);
        Scribe_Values.Look(ref _hasCompressionValve, "hasCompressionValve", false);
        Scribe_Values.Look(ref _hasFermentation, "hasFermentation", false);
        Scribe_Values.Look(ref _hasMultiFeeder, "hasMultiFeeder", false);
        Scribe_Values.Look(ref _fermentationProgressA, "fermentationProgressA", 0f);
        Scribe_Values.Look(ref _fermentationProgressB, "fermentationProgressB", 0f);
        Scribe_Values.Look(ref _occupiedKidneySide, "occupiedKidneySide", null);

        _chamberA ??= new ThingOwner<Thing>(this);
        _chamberB ??= new ThingOwner<Thing>(_chamberBHolder);
        _storeSettingsA ??= CreateDefaultStorageSettings();
        _storeSettingsB ??= CreateDefaultStorageSettings();
        SanitizeLiquidFilter(_storeSettingsA);
        SanitizeLiquidFilter(_storeSettingsB);
        _capacityLimitFraction = Math.Clamp(float.IsFinite(_capacityLimitFraction) ? _capacityLimitFraction : 1f, 0f, 1f);
        _fermentationProgressA = float.IsFinite(_fermentationProgressA) ? Math.Clamp(_fermentationProgressA, 0f, 1f) : 0f;
        _fermentationProgressB = float.IsFinite(_fermentationProgressB) ? Math.Clamp(_fermentationProgressB, 0f, 1f) : 0f;

        if (Scribe.mode == LoadSaveMode.PostLoadInit)
        {
            // Hediff_Implant.ExposeData (via base.ExposeData) removes orphan implants with Part == null
            // directly from hediffSet.hediffs without calling PostRemoved(); only register if still attached.
            if (Part != null && pawn?.health?.hediffSet?.hediffs.Contains(this) == true)
            {
                _isRemoved = false;
                TankUtility.RegisterTank(this);
            }
            else
            {
                _isRemoved = true;
                TankUtility.UnregisterTank(this);
            }
        }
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

        if (_chamberA.Count > 0
            && !TankAttachmentLogic.ShouldSuppressChamberSpoilage(_hasRefrigeration, _hasFermentation, !_hasRefrigeration && _hasFermentation && ChamberHoldsFermentable(_chamberA)))
        {
            _chamberA.DoTick();
        }

        if (IsDualTank
            && _chamberB.Count > 0
            && !TankAttachmentLogic.ShouldSuppressChamberSpoilage(_hasRefrigeration, _hasFermentation, !_hasRefrigeration && _hasFermentation && ChamberHoldsFermentable(_chamberB)))
        {
            _chamberB.DoTick();
        }

        if (pawn != null && pawn.IsHashIntervalTick(PeriodicCheckIntervalTicks))
        {
            if (_hasAutoFeed)
            {
                TryProcessAutoFeed();
            }

            if (_hasFermentation)
            {
                TryProcessFermentation(PeriodicCheckIntervalTicks);
            }
        }
    }

    private void SpawnInstalledAttachmentsToMap()
    {
        Map? map = pawn?.MapHeld;
        IntVec3 pos = pawn?.PositionHeld ?? IntVec3.Invalid;
        if (map != null && pos.IsValid)
        {
            if (_hasAutoFeed) GenPlace.TryPlaceThing(ThingMaker.MakeThing(HumanTankerDefOf.HumanTanker_AutoFeedModule), pos, map, ThingPlaceMode.Near);
            if (_hasRefrigeration) GenPlace.TryPlaceThing(ThingMaker.MakeThing(HumanTankerDefOf.HumanTanker_RefrigerationUnit), pos, map, ThingPlaceMode.Near);
            if (_hasCompressionValve) GenPlace.TryPlaceThing(ThingMaker.MakeThing(HumanTankerDefOf.HumanTanker_CompressionValve), pos, map, ThingPlaceMode.Near);
            if (_hasFermentation) GenPlace.TryPlaceThing(ThingMaker.MakeThing(HumanTankerDefOf.HumanTanker_FermentationModule), pos, map, ThingPlaceMode.Near);
            if (_hasMultiFeeder) GenPlace.TryPlaceThing(ThingMaker.MakeThing(HumanTankerDefOf.HumanTanker_MultiFeederManifold), pos, map, ThingPlaceMode.Near);
        }

        _hasAutoFeed = false;
        _hasRefrigeration = false;
        _hasCompressionValve = false;
        _hasFermentation = false;
        _hasMultiFeeder = false;
        _fermentationProgressA = 0f;
        _fermentationProgressB = 0f;
        _activeExternalFeederIds.Clear();
    }

    private void TryProcessAutoFeed()
    {
        if (!_hasAutoFeed || pawn == null || pawn.Dead)
        {
            return;
        }

        TryProcessAutoFeedHemogen();

        Need_Food? food = pawn.needs?.food;
        if (food == null)
        {
            return;
        }

        if (!TankAttachmentLogic.ShouldAutoFeed(
                _hasAutoFeed,
                food.CurLevelPercentage,
                HumanTankerMod.Settings.AutoFeedThreshold,
                pawn.Dead,
                pawn.Deathresting))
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

    private void TryProcessAutoFeedHemogen()
    {
        if (!ModsConfig.BiotechActive || pawn?.genes == null)
        {
            return;
        }

        Gene_Hemogen? hemogenGene = pawn.genes.GetFirstGeneOfType<Gene_Hemogen>();
        if (hemogenGene == null)
        {
            return;
        }

        if (TryConsumeHemogenFromChamber(_chamberA, hemogenGene))
        {
            return;
        }

        if (IsDualTank)
        {
            TryConsumeHemogenFromChamber(_chamberB, hemogenGene);
        }
    }

    private bool TryConsumeHemogenFromChamber(ThingOwner<Thing> chamber, Gene_Hemogen hemogenGene)
    {
        if (pawn == null)
        {
            return false;
        }

        for (int i = chamber.Count - 1; i >= 0; i--)
        {
            Thing thing = chamber[i];
            if (thing == null || thing.Destroyed)
            {
                continue;
            }

            bool isHemogenPack = string.Equals(thing.def.defName, "HemogenPack", StringComparison.Ordinal);
            if (!TankAttachmentLogic.IsEligibleForAutoFeedHemogen(
                    thing.IngestibleNow,
                    isHemogenPack,
                    pawnIsHemogenic: true,
                    hemogenGene.hemogenPacksAllowed,
                    hemogenGene.ShouldConsumeHemogenNow()))
            {
                continue;
            }

            using (TankUtility.EnterAutoFeedScope())
            {
                float gained = thing.Ingested(pawn, 0f);
                if (gained > 0f && pawn.needs?.food != null)
                {
                    pawn.needs.food.CurLevel = MathF.Min(pawn.needs.food.MaxLevel, pawn.needs.food.CurLevel + gained);
                }
            }

            if (thing.Destroyed || thing.stackCount <= 0)
            {
                chamber.Remove(thing);
            }

            return true;
        }

        return false;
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
            if (thing == null || thing.Destroyed || thing.def.ingestible == null)
            {
                continue;
            }

            bool isHemogenPack = string.Equals(thing.def.defName, "HemogenPack", StringComparison.Ordinal);
            bool isNeverForNutrition = thing.def.ingestible.preferability == FoodPreferability.NeverForNutrition;
            float unitNutrition = thing.GetStatValue(StatDefOf.Nutrition);
            bool willEat = FoodUtility.WillEat(pawn, thing, pawn, careIfNotAcceptableForTitle: false);

            if (!TankAttachmentLogic.IsEligibleForAutoFeedFood(
                    thing.IngestibleNow,
                    thing.def.IsDrug,
                    isNeverForNutrition,
                    isHemogenPack,
                    unitNutrition,
                    willEat))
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

    private static bool ChamberHoldsFermentable(ThingOwner<Thing> chamber)
    {
        for (int i = 0; i < chamber.Count; i++)
        {
            Thing thing = chamber[i];
            if (thing != null && !thing.Destroyed && FermentationCatalog.IsFermentable(thing.def))
            {
                return true;
            }
        }

        return false;
    }

    private static int CountDefInChamber(ThingOwner<Thing> chamber, ThingDef defToCount, bool allowRotten = true)
    {
        int total = 0;
        for (int i = 0; i < chamber.Count; i++)
        {
            Thing thing = chamber[i];
            if (thing == null || thing.Destroyed || thing.def != defToCount)
            {
                continue;
            }

            if (!allowRotten && RottableUtility.GetRotStage(thing) != RotStage.Fresh)
            {
                continue;
            }

            total += thing.stackCount;
        }

        return total;
    }

    private void TryProcessFermentation(int elapsedTicks)
    {
        if (!_hasFermentation)
        {
            return;
        }

        ProcessChamberFermentation(_chamberA, ref _fermentationProgressA, elapsedTicks);
        if (IsDualTank)
        {
            ProcessChamberFermentation(_chamberB, ref _fermentationProgressB, elapsedTicks);
        }
    }

    private static void ProcessChamberFermentation(
        ThingOwner<Thing> chamber,
        ref float progress,
        int elapsedTicks)
    {
        ThingDef? inputDef = null;
        FermentationRecipe recipe = default;
        ThingDef? outputDef = null;
        int totalInput = 0;

        for (int i = 0; i < chamber.Count; i++)
        {
            Thing thing = chamber[i];
            if (thing == null || thing.Destroyed)
            {
                continue;
            }

            if (inputDef == null)
            {
                if (FermentationCatalog.TryGetRecipe(thing.def, out recipe, out outputDef) && outputDef != null)
                {
                    inputDef = thing.def;
                    totalInput += thing.stackCount;
                }
            }
            else if (thing.def == inputDef)
            {
                totalInput += thing.stackCount;
            }
        }

        float effectiveDays = inputDef != null
            ? FermentationRegistry.ComputeEffectiveDays(recipe, HumanTankerMod.Settings.FermentationDays)
            : HumanTankerMod.Settings.FermentationDays;

        FermentationStepResult step = TankAttachmentLogic.AdvanceFermentation(
            progress,
            elapsedTicks,
            effectiveDays,
            hasFermentation: true,
            hasFermentableContent: totalInput > 0);

        progress = step.NewProgress;
        if (!step.Completed || totalInput <= 0 || inputDef == null || outputDef == null)
        {
            return;
        }

        for (int i = chamber.Count - 1; i >= 0; i--)
        {
            if (chamber[i]?.def == inputDef)
            {
                Thing input = chamber[i];
                chamber.Remove(input);
                input.Destroy();
            }
        }

        int remainingOutput = FermentationRegistry.ComputeOutputCount(totalInput, recipe.YieldRatio);
        int stackLimit = Math.Max(1, outputDef.stackLimit);
        ThingDef? outputStuff = outputDef.MadeFromStuff ? GenStuff.DefaultStuffFor(outputDef) : null;
        while (remainingOutput > 0)
        {
            int stackSize = Math.Min(remainingOutput, stackLimit);
            Thing product = ThingMaker.MakeThing(outputDef, outputStuff);
            product.stackCount = stackSize;
            CompQuality? quality = product.TryGetComp<CompQuality>();
            quality?.SetQuality(QualityCategory.Normal, ArtGenerationContext.Colony);
            chamber.TryAdd(product, canMergeWithExistingStacks: true);
            remainingOutput -= stackSize;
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

    private StorageSettings CreateDefaultStorageSettings()
    {
        StorageSettings settings = new(this);
        settings.Priority = StoragePriority.Normal;
        settings.filter.allowedHitPointsConfigurable = false;
        settings.filter.allowedQualitiesConfigurable = false;
        settings.filter.CopyAllowancesFrom(LiquidCatalog.ParentFilter);
        SpecialThingFilterDef? allowRotten = DefDatabase<SpecialThingFilterDef>.GetNamedSilentFail("AllowRotten");
        if (allowRotten != null)
        {
            settings.filter.SetAllow(allowRotten, false);
        }

        return settings;
    }

    private static void SanitizeLiquidFilter(StorageSettings settings)
    {
        settings.filter.allowedHitPointsConfigurable = false;
        settings.filter.allowedQualitiesConfigurable = false;
        settings.filter.AllowedHitPointsPercents = FloatRange.ZeroToOne;
        settings.filter.AllowedQualityLevels = QualityRange.All;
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
