using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using HumanTanker.Core;
using HumanTanker.Mod;
using RimWorld;
using Verse;

namespace HumanTanker.Integrations;

public readonly struct PipeNetHandle
{
    public readonly object? RawPipeNet;
    public readonly string PipeNetDefName;
    public readonly ThingDef LiquidDef;
    public readonly bool IsRefrigeratedNet;
    public readonly int NetKey;

    public PipeNetHandle(object rawPipeNet, string pipeNetDefName, ThingDef liquidDef, bool isRefrigeratedNet)
    {
        RawPipeNet = rawPipeNet;
        PipeNetDefName = pipeNetDefName;
        LiquidDef = liquidDef;
        IsRefrigeratedNet = isRefrigeratedNet;
        NetKey = RuntimeHelpers.GetHashCode(rawPipeNet);
    }

    public bool IsValid => RawPipeNet != null && LiquidDef != null;

    public float GetCurrentStored() => PipeSystemBridge.GetDrawableStored(RawPipeNet);

    public float GetAvailableCapacity() => PipeSystemBridge.GetAcceptableCapacity(RawPipeNet);

    public float TryAddToNet(float amount) => PipeSystemBridge.DistributeAmongStorage(RawPipeNet, amount);

    public float TryDrawFromNet(float amount) => PipeSystemBridge.DrawAmongStorage(RawPipeNet, amount);

    public void CopyNetIngredientsTo(Thing? target) => PipeSystemBridge.CopyNetIngredientsToThing(RawPipeNet, target);

    public void CopyThingIngredientsToNet(Thing? source) => PipeSystemBridge.CopyThingIngredientsToNet(RawPipeNet, source);
}

/// <summary>
/// Zero-dependency reflection adapter for Vanilla Expanded Framework's PipeSystem
/// (supporting VENP's VNPE_NutrientPasteNet and extensible for Equal Milking nets).
/// </summary>
public static class PipeSystemBridge
{
    private const BindingFlags InstanceAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static bool _initialized;
    private static bool _available;
    private static Type? _compResourceType;
    private static Type? _compResourceStorageType;
    private static Type? _compConvertToThingType;
    private static Type? _compPropsResourceType;
    private static Func<object, object?>? _getCompPipeNet;
    private static Func<object, object?>? _getCompProps;
    private static Func<object, Def?>? _getPropsPipeNet;
    private static FieldInfo? _netStoragesField;
    private static MethodInfo? _netDistributeMethod;
    private static MethodInfo? _netDrawMethod;

    // CompResourceStorage live-transfer guards matching VEF's DrawAmongStorage / DistributeAmongStorage IL
    // Compiled once at startup via Expression trees to avoid per-call reflection boxing in hot loops.
    private static Func<object, IList?>? _getNetStorages;
    private static Func<object, float>? _getStorageAmountStored;
    private static Func<object, float>? _getStorageAmountCanAccept;
    private static Func<object, bool>? _getStorageMarkedForTransfer;
    private static Func<object, bool>? _getStorageStunnedByEmp;

    private static readonly Dictionary<string, (string LiquidDefName, bool IsRefrigerated)> RegisteredNets = new(StringComparer.Ordinal)
    {
        ["VNPE_NutrientPasteNet"] = ("MealNutrientPaste", true)
    };

    private static List<ThingDef>? _pipeAccessBuildingDefs;

    public static bool IsAvailable
    {
        get
        {
            EnsureInitialized();
            return _available;
        }
    }

    public static void RegisterPipeNetMapping(string pipeNetDefName, string liquidDefName, bool isRefrigerated)
    {
        if (!string.IsNullOrWhiteSpace(pipeNetDefName) && !string.IsNullOrWhiteSpace(liquidDefName))
        {
            RegisteredNets[pipeNetDefName] = (liquidDefName, isRefrigerated);
            _pipeAccessBuildingDefs = null;
        }
    }

    /// <summary>
    /// Cached list of ThingDefs that are valid pipe-access buildings for any registered PipeNet,
    /// allowing WorkGiver_PipeTransfer to enumerate only ~5-15 pipe endpoints instead of thousands
    /// of BuildingArtificial things on large colonies.
    /// </summary>
    public static IReadOnlyList<ThingDef> GetPipeAccessBuildingDefs()
    {
        EnsureInitialized();
        if (!_available || _compResourceType == null)
        {
            return Array.Empty<ThingDef>();
        }

        if (_pipeAccessBuildingDefs != null)
        {
            return _pipeAccessBuildingDefs;
        }

        List<ThingDef> defs = new();
        List<ThingDef> allDefs = DefDatabase<ThingDef>.AllDefsListForReading;
        for (int i = 0; i < allDefs.Count; i++)
        {
            ThingDef def = allDefs[i];
            if (def?.comps == null || def.comps.Count == 0)
            {
                continue;
            }

            bool hasRegisteredNetComp = false;
            bool hasResourceStorageComp = false;
            for (int c = 0; c < def.comps.Count; c++)
            {
                CompProperties cp = def.comps[c];
                if (cp?.compClass == null)
                {
                    continue;
                }

                if (_compResourceStorageType != null && _compResourceStorageType.IsAssignableFrom(cp.compClass))
                {
                    hasResourceStorageComp = true;
                }

                if (_compPropsResourceType != null && _compPropsResourceType.IsInstanceOfType(cp) && _getPropsPipeNet != null)
                {
                    Def? netDef = _getPropsPipeNet(cp);
                    if (netDef != null && RegisteredNets.ContainsKey(netDef.defName))
                    {
                        hasRegisteredNetComp = true;
                    }
                }
            }

            if (hasRegisteredNetComp && PipeNetTransferRules.IsValidPipeAccessBuilding(def.defName, hasResourceStorageComp))
            {
                defs.Add(def);
            }
        }

        _pipeAccessBuildingDefs = defs;
        return defs;
    }

    public static bool HasAnyPipeAccessBuildingOnMap(Map? map)
    {
        if (map == null || !IsAvailable)
        {
            return false;
        }

        IReadOnlyList<ThingDef> defs = GetPipeAccessBuildingDefs();
        for (int i = 0; i < defs.Count; i++)
        {
            if (map.listerThings.ThingsOfDef(defs[i]).Count > 0)
            {
                return true;
            }
        }

        return false;
    }

    public static bool HasResourceStorageComp(Thing? building)
    {
        EnsureInitialized();
        if (!_available || _compResourceStorageType == null || building is not ThingWithComps twc || twc.AllComps == null)
        {
            return false;
        }

        for (int i = 0; i < twc.AllComps.Count; i++)
        {
            if (twc.AllComps[i] != null && _compResourceStorageType.IsInstanceOfType(twc.AllComps[i]))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsValidPipeAccessBuilding(Thing? building)
    {
        if (building == null)
        {
            return false;
        }

        return PipeNetTransferRules.IsValidPipeAccessBuilding(building.def.defName, HasResourceStorageComp(building));
    }

    /// <summary>
    /// Returns true if a Building_Storage is an auto-dispensing PipeSystem endpoint (CompConvertToThing,
    /// e.g. VNPE_NutrientPasteFeeder / EM_MilkTap / EM_HumanMilkTap) or belongs to the same PipeNet,
    /// so on-demand PipeNet pulls never treat self-net endpoints as external destinations.
    /// </summary>
    public static bool IsPipeStorageEndpointForNet(Thing? building, int sourceNetKey)
    {
        EnsureInitialized();
        if (!_available || building is not ThingWithComps twc || twc.AllComps == null)
        {
            return false;
        }

        for (int i = 0; i < twc.AllComps.Count; i++)
        {
            ThingComp comp = twc.AllComps[i];
            if (comp == null)
            {
                continue;
            }

            if (_compConvertToThingType != null && _compConvertToThingType.IsInstanceOfType(comp))
            {
                return true;
            }

            if (sourceNetKey != 0 && _compResourceType != null && _compResourceType.IsInstanceOfType(comp))
            {
                object? rawNet = _getCompPipeNet?.Invoke(comp);
                if (rawNet != null && RuntimeHelpers.GetHashCode(rawNet) == sourceNetKey)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static bool TryGetPipeNet(Thing? building, out PipeNetHandle handle)
    {
        return TryGetPipeNetForLiquid(building, null, out handle);
    }

    public static bool TryGetPipeNetForLiquid(Thing? building, ThingDef? preferredLiquidDef, out PipeNetHandle handle)
    {
        handle = default;
        EnsureInitialized();
        if (!_available || building is not ThingWithComps twc || twc.AllComps == null)
        {
            return false;
        }

        bool buildingHasEndpoint = false;
        for (int i = 0; i < twc.AllComps.Count; i++)
        {
            ThingComp comp = twc.AllComps[i];
            if (comp != null && IsEndpointComp(comp))
            {
                buildingHasEndpoint = true;
                break;
            }
        }

        for (int i = 0; i < twc.AllComps.Count; i++)
        {
            ThingComp comp = twc.AllComps[i];
            if (comp == null || !_compResourceType!.IsInstanceOfType(comp))
            {
                continue;
            }

            if (!EqualMilkingRules.ShouldIncludePipeComp(buildingHasEndpoint, IsEndpointComp(comp)))
            {
                continue;
            }

            if (TryBuildHandleFromComp(comp, out PipeNetHandle candidate))
            {
                if (preferredLiquidDef == null || candidate.LiquidDef == preferredLiquidDef)
                {
                    handle = candidate;
                    return true;
                }
            }
        }

        return false;
    }

    public static bool TryGetPipeNets(Thing? building, List<PipeNetHandle> results)
    {
        results.Clear();
        EnsureInitialized();
        if (!_available || building is not ThingWithComps twc || twc.AllComps == null)
        {
            return false;
        }

        bool buildingHasEndpoint = false;
        for (int i = 0; i < twc.AllComps.Count; i++)
        {
            ThingComp comp = twc.AllComps[i];
            if (comp != null && IsEndpointComp(comp))
            {
                buildingHasEndpoint = true;
                break;
            }
        }

        for (int i = 0; i < twc.AllComps.Count; i++)
        {
            ThingComp comp = twc.AllComps[i];
            if (comp == null || !_compResourceType!.IsInstanceOfType(comp))
            {
                continue;
            }

            if (!EqualMilkingRules.ShouldIncludePipeComp(buildingHasEndpoint, IsEndpointComp(comp)))
            {
                continue;
            }

            if (TryBuildHandleFromComp(comp, out PipeNetHandle handle))
            {
                results.Add(handle);
            }
        }

        return results.Count > 0;
    }

    private static bool IsEndpointComp(ThingComp comp)
    {
        return (_compResourceStorageType != null && _compResourceStorageType.IsInstanceOfType(comp))
            || (_compConvertToThingType != null && _compConvertToThingType.IsInstanceOfType(comp));
    }

    /// <summary>
    /// Live drawable stored amount across non-EMP-stunned storages (matches VEF DrawAmongStorage IL).
    /// </summary>
    internal static float GetDrawableStored(object? rawPipeNet)
    {
        if (!_available || rawPipeNet == null || _getNetStorages == null || _getStorageAmountStored == null)
        {
            return 0f;
        }

        IList? storages = _getNetStorages(rawPipeNet);
        if (storages == null || storages.Count == 0)
        {
            return 0f;
        }

        float total = 0f;
        for (int i = 0; i < storages.Count; i++)
        {
            object? storage = storages[i];
            if (storage == null)
            {
                continue;
            }

            if (_getStorageStunnedByEmp != null && _getStorageStunnedByEmp(storage))
            {
                continue;
            }

            float amt = _getStorageAmountStored(storage);
            if (float.IsFinite(amt) && amt > 0f)
            {
                total += amt;
            }
        }

        return total;
    }

    /// <summary>
    /// Live acceptable capacity across non-markedForTransfer storages (matches VEF DistributeAmongStorage IL).
    /// </summary>
    internal static float GetAcceptableCapacity(object? rawPipeNet)
    {
        if (!_available || rawPipeNet == null || _getNetStorages == null || _getStorageAmountCanAccept == null)
        {
            return 0f;
        }

        IList? storages = _getNetStorages(rawPipeNet);
        if (storages == null || storages.Count == 0)
        {
            return 0f;
        }

        float total = 0f;
        for (int i = 0; i < storages.Count; i++)
        {
            object? storage = storages[i];
            if (storage == null)
            {
                continue;
            }

            if (_getStorageMarkedForTransfer != null && _getStorageMarkedForTransfer(storage))
            {
                continue;
            }

            float cap = _getStorageAmountCanAccept(storage);
            if (float.IsFinite(cap) && cap > 0f)
            {
                total += cap;
            }
        }

        return total;
    }

    internal static float DistributeAmongStorage(object? rawPipeNet, float amount)
    {
        if (!_available || rawPipeNet == null || _netDistributeMethod == null || _netStoragesField == null || !float.IsFinite(amount) || amount <= 0f)
        {
            return 0f;
        }

        if (_netStoragesField.GetValue(rawPipeNet) is not IList storages || storages.Count == 0)
        {
            return 0f;
        }

        object?[] args = [amount, 0f, storages, false]; // allowOverflow = false
        _netDistributeMethod.Invoke(rawPipeNet, args);
        return args[1] is float stored && float.IsFinite(stored) ? stored : 0f;
    }

    internal static float DrawAmongStorage(object? rawPipeNet, float amount)
    {
        if (!_available || rawPipeNet == null || _netDrawMethod == null || _netStoragesField == null || !float.IsFinite(amount) || amount <= 0f)
        {
            return 0f;
        }

        if (_netStoragesField.GetValue(rawPipeNet) is not IList storages || storages.Count == 0)
        {
            return 0f;
        }

        object?[] args = [amount, 0f, storages, false]; // drawFromOverflow = false
        _netDrawMethod.Invoke(rawPipeNet, args);
        return args[1] is float drawn && float.IsFinite(drawn) ? drawn : 0f;
    }

    /// <summary>
    /// Syncs vanilla CompIngredients (including VENP's CompRegisterIngredients subclass)
    /// from PipeNet storages onto a meal/liquid item drawn into a tank.
    /// </summary>
    internal static void CopyNetIngredientsToThing(object? rawPipeNet, Thing? target)
    {
        if (!_available || rawPipeNet == null || target == null || _netStoragesField == null)
        {
            return;
        }

        CompIngredients? targetIngredients = target.TryGetComp<CompIngredients>();
        if (targetIngredients == null)
        {
            return;
        }

        if (_netStoragesField.GetValue(rawPipeNet) is not IList storages || storages.Count == 0)
        {
            return;
        }

        for (int i = 0; i < storages.Count; i++)
        {
            if (storages[i] is not ThingComp storageComp || storageComp.parent == null)
            {
                continue;
            }

            CompIngredients? storageIngredients = storageComp.parent.TryGetComp<CompIngredients>();
            if (storageIngredients?.ingredients == null)
            {
                continue;
            }

            for (int j = 0; j < storageIngredients.ingredients.Count; j++)
            {
                ThingDef? ing = storageIngredients.ingredients[j];
                if (ing != null)
                {
                    targetIngredients.RegisterIngredient(ing);
                }
            }
        }
    }

    /// <summary>
    /// Syncs vanilla CompIngredients from a tank liquid item back onto non-empty PipeNet storages
    /// (preserving VENP's CompRegisterIngredients for taboo/Ideology meals).
    /// </summary>
    internal static void CopyThingIngredientsToNet(object? rawPipeNet, Thing? source)
    {
        if (!_available || rawPipeNet == null || source == null || _netStoragesField == null)
        {
            return;
        }

        CompIngredients? sourceIngredients = source.TryGetComp<CompIngredients>();
        if (sourceIngredients?.ingredients == null || sourceIngredients.ingredients.Count == 0)
        {
            return;
        }

        if (_netStoragesField.GetValue(rawPipeNet) is not IList storages || storages.Count == 0)
        {
            return;
        }

        for (int i = 0; i < storages.Count; i++)
        {
            object? storage = storages[i];
            if (storage is not ThingComp storageComp || storageComp.parent == null)
            {
                continue;
            }

            if (_getStorageMarkedForTransfer != null && _getStorageMarkedForTransfer(storage))
            {
                continue;
            }

            if (_getStorageAmountStored != null)
            {
                float stored = _getStorageAmountStored(storage);
                if (!float.IsFinite(stored) || stored <= 0f)
                {
                    continue;
                }
            }

            CompIngredients? storageIngredients = storageComp.parent.TryGetComp<CompIngredients>();
            if (storageIngredients == null)
            {
                continue;
            }

            for (int j = 0; j < sourceIngredients.ingredients.Count; j++)
            {
                ThingDef? ing = sourceIngredients.ingredients[j];
                if (ing != null)
                {
                    storageIngredients.RegisterIngredient(ing);
                }
            }
        }
    }

    private static bool TryBuildHandleFromComp(ThingComp comp, out PipeNetHandle handle)
    {
        handle = default;
        object? props = _getCompProps?.Invoke(comp);
        if (props == null)
        {
            return false;
        }

        Def? pipeNetDef = _getPropsPipeNet?.Invoke(props);
        if (pipeNetDef == null || !RegisteredNets.TryGetValue(pipeNetDef.defName, out (string LiquidDefName, bool IsRefrigerated) mapping))
        {
            return false;
        }

        object? rawNet = _getCompPipeNet?.Invoke(comp);
        if (rawNet == null)
        {
            return false;
        }

        ThingDef? liquidDef = DefDatabase<ThingDef>.GetNamedSilentFail(mapping.LiquidDefName);
        if (liquidDef == null)
        {
            return false;
        }

        handle = new PipeNetHandle(rawNet, pipeNetDef.defName, liquidDef, mapping.IsRefrigerated);
        return true;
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
            _compResourceType = GenTypes.GetTypeInAnyAssembly("PipeSystem.CompResource");
            Type? pipeNetType = GenTypes.GetTypeInAnyAssembly("PipeSystem.PipeNet");
            _compResourceStorageType = GenTypes.GetTypeInAnyAssembly("PipeSystem.CompResourceStorage");
            _compConvertToThingType = GenTypes.GetTypeInAnyAssembly("PipeSystem.CompConvertToThing");
            _compPropsResourceType = GenTypes.GetTypeInAnyAssembly("PipeSystem.CompProperties_Resource");
            Type? compPropsType = _compPropsResourceType;

            if (_compResourceType == null || pipeNetType == null || _compResourceStorageType == null || compPropsType == null)
            {
                _available = false;
                return;
            }

            PropertyInfo? compPipeNetProp = _compResourceType.GetProperty("PipeNet", InstanceAll);
            PropertyInfo? compPropsProp = _compResourceType.GetProperty("Props", InstanceAll);
            FieldInfo? propsPipeNetField = compPropsType.GetField("pipeNet", InstanceAll);
            _netStoragesField = pipeNetType.GetField("storages", InstanceAll);

            _getCompPipeNet = compPipeNetProp != null ? CompilePropertyGetter<object?>(_compResourceType, compPipeNetProp) : null;
            _getCompProps = compPropsProp != null ? CompilePropertyGetter<object?>(_compResourceType, compPropsProp) : null;
            _getPropsPipeNet = propsPipeNetField != null ? CompileFieldGetter<Def?>(compPropsType, propsPipeNetField) : null;

            PropertyInfo? storageAmountStoredProp = _compResourceStorageType.GetProperty("AmountStored", InstanceAll);
            PropertyInfo? storageAmountCanAcceptProp = _compResourceStorageType.GetProperty("AmountCanAccept", InstanceAll);
            FieldInfo? storageMarkedForTransferField = _compResourceStorageType.GetField("markedForTransfer", InstanceAll);
            PropertyInfo? storageStunnedByEmpProp = _compResourceStorageType.GetProperty("StunnedByEMP", InstanceAll);

            _getNetStorages = _netStoragesField != null ? CompileFieldGetter<IList?>(pipeNetType, _netStoragesField) : null;
            _getStorageAmountStored = storageAmountStoredProp != null ? CompilePropertyGetter<float>(_compResourceStorageType, storageAmountStoredProp) : null;
            _getStorageAmountCanAccept = storageAmountCanAcceptProp != null ? CompilePropertyGetter<float>(_compResourceStorageType, storageAmountCanAcceptProp) : null;
            _getStorageMarkedForTransfer = storageMarkedForTransferField != null ? CompileFieldGetter<bool>(_compResourceStorageType, storageMarkedForTransferField) : null;
            _getStorageStunnedByEmp = storageStunnedByEmpProp != null ? CompilePropertyGetter<bool>(_compResourceStorageType, storageStunnedByEmpProp) : null;

            Type listStorageType = typeof(List<>).MakeGenericType(_compResourceStorageType);
            Type floatByRef = typeof(float).MakeByRefType();

            _netDistributeMethod = pipeNetType.GetMethod(
                "DistributeAmongStorage",
                InstanceAll,
                null,
                [typeof(float), floatByRef, listStorageType, typeof(bool)],
                null);

            _netDrawMethod = pipeNetType.GetMethod(
                "DrawAmongStorage",
                InstanceAll,
                null,
                [typeof(float), floatByRef, listStorageType, typeof(bool)],
                null);

            _available = _getCompPipeNet != null
                && _getCompProps != null
                && _getPropsPipeNet != null
                && _netStoragesField != null
                && _getNetStorages != null
                && _getStorageAmountStored != null
                && _getStorageAmountCanAccept != null
                && _netDistributeMethod != null
                && _netDrawMethod != null;

            if (_available)
            {
                HumanTankerLog.Debug("VEF PipeSystem soft integration bound cleanly.");
            }
            else
            {
                HumanTankerLog.Warning("VEF PipeSystem detected but expected PipeNet API signatures were incomplete; PipeSystem integration disabled.");
            }
        }
        catch (Exception ex)
        {
            _available = false;
            HumanTankerLog.Warning($"Failed to bind VEF PipeSystem soft integration; disabling safely. Details: {ex.Message}");
        }
    }

    private static Func<object, TResult>? CompilePropertyGetter<TResult>(Type declaringType, PropertyInfo prop)
    {
        MethodInfo? getter = prop.GetGetMethod(nonPublic: true);
        if (getter == null)
        {
            return null;
        }

        ParameterExpression param = Expression.Parameter(typeof(object), "obj");
        UnaryExpression cast = Expression.Convert(param, declaringType);
        MethodCallExpression call = Expression.Call(cast, getter);
        Expression body = call.Type == typeof(TResult) ? call : Expression.Convert(call, typeof(TResult));
        return Expression.Lambda<Func<object, TResult>>(body, param).Compile();
    }

    private static Func<object, TResult>? CompileFieldGetter<TResult>(Type declaringType, FieldInfo field)
    {
        ParameterExpression param = Expression.Parameter(typeof(object), "obj");
        UnaryExpression cast = Expression.Convert(param, declaringType);
        MemberExpression access = Expression.Field(cast, field);
        Expression body = access.Type == typeof(TResult) ? access : Expression.Convert(access, typeof(TResult));
        return Expression.Lambda<Func<object, TResult>>(body, param).Compile();
    }
}
