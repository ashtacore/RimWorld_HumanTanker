using System;
using System.Linq.Expressions;
using System.Reflection;
using HumanTanker.Core;
using HumanTanker.Mod;
using Verse;

namespace HumanTanker.Integrations;

/// <summary>
/// Soft zero-dependency integration for Prison Expanded (ZIPender.PrisonExpanded, Steam Workshop 3827258534).
/// Respects painted-prison regimes (Lockup/Sleep/Eat/Yard/Wash vs Work/Free), solitary confinement,
/// and active penal-squad mobilization while leaving unmanaged vanilla prisons untouched.
/// </summary>
public static class PrisonExpandedBridge
{
    private const BindingFlags StaticAll = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags InstanceAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static bool _initialized;
    private static bool _available;
    private static bool _loggedRuntimeFailure;

    private static MethodInfo? _tryGetManagedMethod;
    private static Func<object, object, int>? _effectivePhaseInt;
    private static Func<int, bool>? _phaseIsConfined;
    private static Func<Pawn, bool>? _confinedNodeSatisfied;
    private static Func<Pawn, bool>? _penalActiveSatisfied;

    [ThreadStatic]
    private static object?[]? _tryGetManagedArgs;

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
            bool isPenalActive = _penalActiveSatisfied != null && _penalActiveSatisfied(pawn);
            if (isPenalActive)
            {
                return PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(
                    isManagedPrisoner: false,
                    isConfined: false,
                    regimePhaseValue: (int)PrisonExpandedRegimePhase.Lockup,
                    isPenalActive: true);
            }

            bool isManaged = false;
            int phaseVal = (int)PrisonExpandedRegimePhase.Work;
            bool isConfined = _confinedNodeSatisfied != null && _confinedNodeSatisfied(pawn);

            if (_tryGetManagedMethod != null && _effectivePhaseInt != null)
            {
                object?[] args = _tryGetManagedArgs ??= new object?[3];
                args[0] = pawn;
                args[1] = null;
                args[2] = null;

                object? managedResult = _tryGetManagedMethod.Invoke(null, args);
                object? prison = args[1];
                object? record = args[2];
                args[0] = null;
                args[1] = null;
                args[2] = null;

                if (managedResult is true && prison != null && record != null)
                {
                    isManaged = true;
                    phaseVal = _effectivePhaseInt(record, prison);
                    if (_phaseIsConfined != null && _phaseIsConfined(phaseVal))
                    {
                        isConfined = true;
                    }
                }
            }

            return PrisonerTankWorkRules.AllowsTankWorkInPrisonExpanded(
                isManagedPrisoner: isManaged,
                isConfined: isConfined,
                regimePhaseValue: phaseVal,
                isPenalActive: false);
        }
        catch (Exception ex)
        {
            if (!_loggedRuntimeFailure)
            {
                _loggedRuntimeFailure = true;
                HumanTankerLog.Warning($"Prison Expanded soft check failed safely; allowing fallback prisoner tank work. Details: {ex.Message}");
            }

            return true;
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

            if (regimeUtilType == null || phaseType == null || prisonCompType == null || recordType == null)
            {
                _available = false;
                return;
            }

            _tryGetManagedMethod = regimeUtilType.GetMethod(
                "TryGetManaged",
                StaticAll,
                null,
                [typeof(Pawn), prisonCompType.MakeByRefType(), recordType.MakeByRefType()],
                null);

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

            _confinedNodeSatisfied = CompileThinkNodeSatisfied("PrisonExpanded.Regime.ThinkNode_ConditionalConfined");
            _penalActiveSatisfied = CompileThinkNodeSatisfied("PrisonExpanded.Penal.ThinkNode_ConditionalPenalActive");

            _available = _tryGetManagedMethod != null && _effectivePhaseInt != null;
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
