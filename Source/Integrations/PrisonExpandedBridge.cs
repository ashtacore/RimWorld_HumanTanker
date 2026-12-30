using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using HumanTanker.Core;
using HumanTanker.Mod;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Integrations;

public readonly struct PrisonExpandedSectorContext
{
    public readonly bool IsManaged;
    internal readonly object? PrisonComponent;
    public readonly byte AllowedSectorMask;

    internal PrisonExpandedSectorContext(bool isManaged, object? prisonComponent, byte allowedSectorMask)
    {
        IsManaged = isManaged;
        PrisonComponent = prisonComponent;
        AllowedSectorMask = allowedSectorMask;
    }
}

/// <summary>
/// Soft zero-dependency integration for Prison Expanded (ZIPender.PrisonExpanded, Steam Workshop 3827258534).
/// Uses compiled Expression delegates (zero reflection boxing/allocations) to enforce:
/// 1. Regime phase gating (Work phase only for managed prisoners, preserving Free recreation/joy).
/// 2. Confinement / solitary checks (AccessRules.IsConfinedNow, PrisonerRecord.InSolitary, RegimePhaseUtility.IsConfined).
/// 3. Active penal-squad exclusion (ThinkNode_ConditionalPenalActive).
/// 4. Security-tier sector confinement (PrisonMapComponent.SectorAt vs SecurityTierUtility.AllowedSectorMask).
/// </summary>
public static class PrisonExpandedBridge
{
    private const BindingFlags StaticAll = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags InstanceAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private delegate bool TryGetManagedDelegate(Pawn pawn, out object? prison, out object? record);

    private static bool _initialized;
    private static bool _available;
    private static bool _loggedRuntimeFailure;

    private static TryGetManagedDelegate? _tryGetManaged;
    private static Func<Pawn, object?>? _getRecord;
    private static Func<object, bool>? _recordInSolitary;
    private static Func<object, byte>? _recordAllowedSectorMask;
    private static Func<object, object, int>? _effectivePhaseInt;
    private static Func<int, bool>? _phaseIsConfined;
    private static Func<object, object, bool>? _accessIsConfinedNow;
    private static Func<object, IntVec3, int>? _sectorAtInt;
    private static Func<Pawn, bool>? _penalActiveSatisfied;

    public static bool IsAvailable
    {
        get
        {
            EnsureInitialized();
            return _available;
        }
    }

    public static bool AllowsTankWork(Pawn? pawn)
    {
        if (pawn == null || !pawn.IsPrisonerOfColony)
        {
            return true;
        }

        EnsureInitialized();
        if (!_available)
        {
            return true;
        }

        try
        {
            if (_penalActiveSatisfied != null && _penalActiveSatisfied(pawn))
            {
                return PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(
                    isManagedPrisoner: false,
                    isConfined: false,
                    regimePhaseValue: (int)PrisonExpandedRegimePhase.Lockup,
                    isPenalActive: true);
            }

            if (_tryGetManaged != null && _tryGetManaged(pawn, out object? prison, out object? record) && prison != null && record != null)
            {
                int phaseVal = _effectivePhaseInt != null
                    ? _effectivePhaseInt(record, prison)
                    : (int)PrisonExpandedRegimePhase.Lockup;

                bool isConfined = (_recordInSolitary != null && _recordInSolitary(record))
                    || (_accessIsConfinedNow != null && _accessIsConfinedNow(record, prison))
                    || (_phaseIsConfined != null && _phaseIsConfined(phaseVal));

                return PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(
                    isManagedPrisoner: true,
                    isConfined: isConfined,
                    regimePhaseValue: phaseVal,
                    isPenalActive: false);
            }

            // Unmanaged prisoner or PE Regime module disabled: still respect solitary confinement if active
            bool solitary = false;
            if (_getRecord != null && _recordInSolitary != null)
            {
                object? unmanagedRecord = _getRecord(pawn);
                if (unmanagedRecord != null)
                {
                    solitary = _recordInSolitary(unmanagedRecord);
                }
            }

            return PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(
                isManagedPrisoner: false,
                isConfined: solitary,
                regimePhaseValue: (int)PrisonExpandedRegimePhase.Work,
                isPenalActive: false);
        }
        catch (Exception ex)
        {
            LogRuntimeFailureOnce(ex);
            return true;
        }
    }

    public static PrisonExpandedSectorContext GetSectorContext(Pawn? pawn)
    {
        if (pawn == null || !pawn.IsPrisonerOfColony)
        {
            return default;
        }

        EnsureInitialized();
        if (!_available || _tryGetManaged == null || _recordAllowedSectorMask == null || _sectorAtInt == null)
        {
            return default;
        }

        try
        {
            if (_tryGetManaged(pawn, out object? prison, out object? record) && prison != null && record != null)
            {
                byte mask = _recordAllowedSectorMask(record);
                return new PrisonExpandedSectorContext(isManaged: true, prison, mask);
            }
        }
        catch (Exception ex)
        {
            LogRuntimeFailureOnce(ex);
        }

        return default;
    }

    public static bool IsCellAllowed(in PrisonExpandedSectorContext ctx, IntVec3 cell)
    {
        if (!ctx.IsManaged || ctx.PrisonComponent == null || _sectorAtInt == null)
        {
            return true;
        }

        if (!cell.IsValid)
        {
            return false;
        }

        try
        {
            int sectorVal = _sectorAtInt(ctx.PrisonComponent, cell);
            return PrisonerTankWorkRules.IsSectorAllowed(sectorVal, ctx.AllowedSectorMask);
        }
        catch (Exception ex)
        {
            LogRuntimeFailureOnce(ex);
            return true;
        }
    }

    public static bool IsCellAllowedForPrisoner(Pawn? pawn, IntVec3 cell)
    {
        if (pawn == null || !pawn.IsPrisonerOfColony)
        {
            return true;
        }

        PrisonExpandedSectorContext ctx = GetSectorContext(pawn);
        return IsCellAllowed(in ctx, cell);
    }

    /// <summary>
    /// Finds the best better storage cell for a pawn, confining Prison Expanded managed prisoners to
    /// their allowed sectors so higher-priority out-of-sector colony stockpiles never shadow valid
    /// in-sector storage.
    /// </summary>
    public static bool TryFindBestBetterStoreCell(
        Thing sample,
        Pawn pawn,
        Map map,
        StoragePriority minExclusivePriority,
        Faction expectedFaction,
        out IntVec3 foundCell,
        bool needAccurateResult = true)
    {
        foundCell = IntVec3.Invalid;
        if (sample == null || pawn == null || map == null)
        {
            return false;
        }

        PrisonExpandedSectorContext ctx = GetSectorContext(pawn);
        if (!ctx.IsManaged)
        {
            return StoreUtility.TryFindBestBetterStoreCellFor(
                sample,
                pawn,
                map,
                minExclusivePriority,
                expectedFaction,
                out foundCell,
                needAccurateResult);
        }

        if (map.haulDestinationManager == null)
        {
            return false;
        }

        List<SlotGroup> groups = map.haulDestinationManager.AllGroupsListInPriorityOrder;
        StoragePriority bestFoundPriority = minExclusivePriority;
        float bestDistSq = float.MaxValue;
        IntVec3 pawnPos = pawn.Position;

        for (int i = 0; i < groups.Count; i++)
        {
            SlotGroup group = groups[i];
            StoragePriority groupPriority = group.Settings.Priority;
            if (groupPriority < bestFoundPriority || groupPriority <= minExclusivePriority)
            {
                break; // Sorted descending by priority
            }

            if (groupPriority == bestFoundPriority && foundCell.IsValid && !needAccurateResult)
            {
                break;
            }

            if (group.parent == null || !group.parent.HaulDestinationEnabled || group.parent is Pawn)
            {
                continue;
            }

            if (group.parent is Thing parentThing && parentThing.Faction != expectedFaction)
            {
                continue;
            }

            if (!group.Settings.AllowedToAccept(sample))
            {
                continue;
            }

            List<IntVec3> cells = group.CellsList;
            for (int c = 0; c < cells.Count; c++)
            {
                IntVec3 cell = cells[c];
                if (!cell.IsValid || !IsCellAllowed(in ctx, cell) || cell.ContainsStaticFire(map))
                {
                    continue;
                }

                float distSq = (cell - pawnPos).LengthHorizontalSquared;
                if (groupPriority == bestFoundPriority && distSq >= bestDistSq)
                {
                    continue;
                }

                if (!StoreUtility.IsGoodStoreCell(cell, map, sample, pawn, expectedFaction))
                {
                    continue;
                }

                if (!pawn.CanReserveAndReach(cell, PathEndMode.ClosestTouch, Danger.Some))
                {
                    continue;
                }

                bestFoundPriority = groupPriority;
                bestDistSq = distSq;
                foundCell = cell;

                if (!needAccurateResult)
                {
                    return true;
                }
            }
        }

        return foundCell.IsValid;
    }

    private static void LogRuntimeFailureOnce(Exception ex)
    {
        if (!_loggedRuntimeFailure)
        {
            _loggedRuntimeFailure = true;
            HumanTankerLog.Warning($"Prison Expanded soft check failed safely; allowing fallback prisoner tank work. Details: {ex.Message}");
        }
    }

    private static void EnsureInitialized()
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        try
        {
            Type? regimeUtilType = GenTypes.GetTypeInAnyAssembly("PrisonExpanded.Regime.RegimeUtility");
            Type? phaseType = GenTypes.GetTypeInAnyAssembly("PrisonExpanded.Regime.RegimePhase");
            Type? phaseUtilType = GenTypes.GetTypeInAnyAssembly("PrisonExpanded.Regime.RegimePhaseUtility");
            Type? prisonCompType = GenTypes.GetTypeInAnyAssembly("PrisonExpanded.Prison.PrisonMapComponent");
            Type? recordType = GenTypes.GetTypeInAnyAssembly("PrisonExpanded.Prisoners.PrisonerRecord");
            Type? recordsType = GenTypes.GetTypeInAnyAssembly("PrisonExpanded.Prisoners.PrisonerRecords");
            Type? tierType = GenTypes.GetTypeInAnyAssembly("PrisonExpanded.Prisoners.SecurityTier");
            Type? tierUtilType = GenTypes.GetTypeInAnyAssembly("PrisonExpanded.Prisoners.SecurityTierUtility");
            Type? accessRulesType = GenTypes.GetTypeInAnyAssembly("PrisonExpanded.Access.AccessRules");

            if (regimeUtilType == null || phaseType == null || prisonCompType == null || recordType == null)
            {
                _available = false;
                return;
            }

            MethodInfo? tryGetManagedMethod = regimeUtilType.GetMethod(
                "TryGetManaged",
                StaticAll,
                null,
                [typeof(Pawn), prisonCompType.MakeByRefType(), recordType.MakeByRefType()],
                null);
            if (tryGetManagedMethod != null)
            {
                _tryGetManaged = CompileTryGetManaged(tryGetManagedMethod, prisonCompType, recordType);
            }

            MethodInfo? effectivePhaseMethod = regimeUtilType.GetMethod(
                "EffectivePhase",
                StaticAll,
                null,
                [recordType, prisonCompType],
                null);
            if (effectivePhaseMethod != null)
            {
                ParameterExpression recParam = Expression.Parameter(typeof(object), "record");
                ParameterExpression prisonParam = Expression.Parameter(typeof(object), "prison");
                MethodCallExpression call = Expression.Call(
                    effectivePhaseMethod,
                    Expression.Convert(recParam, recordType),
                    Expression.Convert(prisonParam, prisonCompType));
                _effectivePhaseInt = Expression.Lambda<Func<object, object, int>>(
                    Expression.Convert(call, typeof(int)),
                    recParam,
                    prisonParam).Compile();
            }

            if (phaseUtilType != null)
            {
                MethodInfo? isConfinedMethod = phaseUtilType.GetMethod("IsConfined", StaticAll, null, [phaseType], null);
                if (isConfinedMethod != null && isConfinedMethod.ReturnType == typeof(bool))
                {
                    ParameterExpression phaseIntParam = Expression.Parameter(typeof(int), "phase");
                    MethodCallExpression call = Expression.Call(isConfinedMethod, Expression.Convert(phaseIntParam, phaseType));
                    _phaseIsConfined = Expression.Lambda<Func<int, bool>>(call, phaseIntParam).Compile();
                }
            }

            if (recordsType != null)
            {
                MethodInfo? getMethod = recordsType.GetMethod("Get", StaticAll, null, [typeof(Pawn)], null);
                if (getMethod != null)
                {
                    ParameterExpression pawnParam = Expression.Parameter(typeof(Pawn), "pawn");
                    MethodCallExpression call = Expression.Call(getMethod, pawnParam);
                    _getRecord = Expression.Lambda<Func<Pawn, object?>>(Expression.Convert(call, typeof(object)), pawnParam).Compile();
                }
            }

            PropertyInfo? inSolitaryProp = recordType.GetProperty("InSolitary", InstanceAll);
            MethodInfo? inSolitaryGetter = inSolitaryProp?.GetGetMethod(nonPublic: true);
            if (inSolitaryGetter != null && inSolitaryGetter.ReturnType == typeof(bool))
            {
                ParameterExpression recParam = Expression.Parameter(typeof(object), "record");
                MethodCallExpression call = Expression.Call(Expression.Convert(recParam, recordType), inSolitaryGetter);
                _recordInSolitary = Expression.Lambda<Func<object, bool>>(call, recParam).Compile();
            }

            PropertyInfo? tierProp = recordType.GetProperty("Tier", InstanceAll);
            MethodInfo? tierGetter = tierProp?.GetGetMethod(nonPublic: true);
            if (tierGetter != null && tierType != null && tierUtilType != null)
            {
                MethodInfo? allowedMaskMethod = tierUtilType.GetMethod("AllowedSectorMask", StaticAll, null, [tierType], null);
                if (allowedMaskMethod != null && allowedMaskMethod.ReturnType == typeof(byte))
                {
                    ParameterExpression recParam = Expression.Parameter(typeof(object), "record");
                    MethodCallExpression getTier = Expression.Call(Expression.Convert(recParam, recordType), tierGetter);
                    MethodCallExpression callMask = Expression.Call(allowedMaskMethod, getTier);
                    _recordAllowedSectorMask = Expression.Lambda<Func<object, byte>>(callMask, recParam).Compile();
                }

                if (accessRulesType != null)
                {
                    MethodInfo? confinedNowMethod = accessRulesType.GetMethod(
                        "IsConfinedNow",
                        StaticAll,
                        null,
                        [recordType, tierType, prisonCompType],
                        null);
                    if (confinedNowMethod != null && confinedNowMethod.ReturnType == typeof(bool))
                    {
                        ParameterExpression recParam = Expression.Parameter(typeof(object), "record");
                        ParameterExpression prisonParam = Expression.Parameter(typeof(object), "prison");
                        UnaryExpression recCast = Expression.Convert(recParam, recordType);
                        MethodCallExpression getTier = Expression.Call(recCast, tierGetter);
                        MethodCallExpression callConfined = Expression.Call(
                            confinedNowMethod,
                            recCast,
                            getTier,
                            Expression.Convert(prisonParam, prisonCompType));
                        _accessIsConfinedNow = Expression.Lambda<Func<object, object, bool>>(callConfined, recParam, prisonParam).Compile();
                    }
                }
            }

            MethodInfo? sectorAtMethod = prisonCompType.GetMethod("SectorAt", InstanceAll, null, [typeof(IntVec3)], null);
            if (sectorAtMethod != null)
            {
                ParameterExpression prisonParam = Expression.Parameter(typeof(object), "prison");
                ParameterExpression cellParam = Expression.Parameter(typeof(IntVec3), "cell");
                MethodCallExpression call = Expression.Call(Expression.Convert(prisonParam, prisonCompType), sectorAtMethod, cellParam);
                _sectorAtInt = Expression.Lambda<Func<object, IntVec3, int>>(
                    Expression.Convert(call, typeof(int)),
                    prisonParam,
                    cellParam).Compile();
            }

            _penalActiveSatisfied = CompileThinkNodeSatisfied("PrisonExpanded.Penal.ThinkNode_ConditionalPenalActive");

            _available = _tryGetManaged != null && _effectivePhaseInt != null;
            if (_available)
            {
                HumanTankerLog.Debug("Prison Expanded soft integration bound cleanly.");
            }
            else
            {
                HumanTankerLog.Warning("Prison Expanded detected but expected RegimeUtility API signatures were incomplete; Prison Expanded regime gating disabled.");
            }
        }
        catch (Exception ex)
        {
            _available = false;
            HumanTankerLog.Warning($"Failed to bind Prison Expanded soft integration; disabling safely. Details: {ex.Message}");
        }
    }

    private static TryGetManagedDelegate CompileTryGetManaged(MethodInfo method, Type prisonCompType, Type recordType)
    {
        ParameterExpression pawnParam = Expression.Parameter(typeof(Pawn), "pawn");
        ParameterExpression outPrisonParam = Expression.Parameter(typeof(object).MakeByRefType(), "prison");
        ParameterExpression outRecordParam = Expression.Parameter(typeof(object).MakeByRefType(), "record");

        ParameterExpression prisonVar = Expression.Variable(prisonCompType, "p");
        ParameterExpression recordVar = Expression.Variable(recordType, "r");
        ParameterExpression resultVar = Expression.Variable(typeof(bool), "ok");

        BlockExpression body = Expression.Block(
            [prisonVar, recordVar, resultVar],
            Expression.Assign(resultVar, Expression.Call(method, pawnParam, prisonVar, recordVar)),
            Expression.Assign(outPrisonParam, Expression.Convert(prisonVar, typeof(object))),
            Expression.Assign(outRecordParam, Expression.Convert(recordVar, typeof(object))),
            resultVar);

        return Expression.Lambda<TryGetManagedDelegate>(body, pawnParam, outPrisonParam, outRecordParam).Compile();
    }

    private static Func<Pawn, bool>? CompileThinkNodeSatisfied(string typeName)
    {
        Type? nodeType = GenTypes.GetTypeInAnyAssembly(typeName);
        if (nodeType == null || nodeType.IsAbstract)
        {
            return null;
        }

        MethodInfo? satisfiedMethod = nodeType.GetMethod("Satisfied", InstanceAll, null, [typeof(Pawn)], null);
        if (satisfiedMethod == null || satisfiedMethod.ReturnType != typeof(bool))
        {
            return null;
        }

        object? instance = Activator.CreateInstance(nodeType);
        if (instance == null)
        {
            return null;
        }

        ParameterExpression pawnParam = Expression.Parameter(typeof(Pawn), "pawn");
        MethodCallExpression call = Expression.Call(Expression.Constant(instance, nodeType), satisfiedMethod, pawnParam);
        return Expression.Lambda<Func<Pawn, bool>>(call, pawnParam).Compile();
    }
}
