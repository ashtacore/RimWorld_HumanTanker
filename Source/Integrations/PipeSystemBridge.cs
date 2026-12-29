using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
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

    public float GetCurrentStored() => PipeSystemBridge.GetCurrentStored(RawPipeNet);

    public float GetAvailableCapacity() => PipeSystemBridge.GetAvailableCapacity(RawPipeNet);

    public float TryAddToNet(float amount) => PipeSystemBridge.DistributeAmongStorage(RawPipeNet, amount);

    public float TryDrawFromNet(float amount) => PipeSystemBridge.DrawAmongStorage(RawPipeNet, amount);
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
    private static PropertyInfo? _compPipeNetProp;
    private static PropertyInfo? _compPropsProp;
    private static FieldInfo? _propsPipeNetField;
    private static MethodInfo? _netCurrentStoredMethod;
    private static PropertyInfo? _netAvailableCapacityProp;
    private static FieldInfo? _netStoragesField;
    private static MethodInfo? _netDistributeMethod;
    private static MethodInfo? _netDrawMethod;

    private static readonly Dictionary<string, (string LiquidDefName, bool IsRefrigerated)> RegisteredNets = new(StringComparer.Ordinal)
    {
        ["VNPE_NutrientPasteNet"] = ("MealNutrientPaste", true)
    };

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
        }
    }

    public static bool TryGetPipeNet(Thing? building, out PipeNetHandle handle)
    {
        handle = default;
        EnsureInitialized();
        if (!_available || building is not ThingWithComps twc || twc.AllComps == null)
        {
            return false;
        }

        for (int i = 0; i < twc.AllComps.Count; i++)
        {
            ThingComp comp = twc.AllComps[i];
            if (comp == null || !_compResourceType!.IsInstanceOfType(comp))
            {
                continue;
            }

            if (TryBuildHandleFromComp(comp, out handle))
            {
                return true;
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

        for (int i = 0; i < twc.AllComps.Count; i++)
        {
            ThingComp comp = twc.AllComps[i];
            if (comp == null || !_compResourceType!.IsInstanceOfType(comp))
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

    internal static float GetCurrentStored(object? rawPipeNet)
    {
        if (!_available || rawPipeNet == null || _netCurrentStoredMethod == null)
        {
            return 0f;
        }

        object? val = _netCurrentStoredMethod.Invoke(rawPipeNet, null);
        return val is float f && float.IsFinite(f) ? f : 0f;
    }

    internal static float GetAvailableCapacity(object? rawPipeNet)
    {
        if (!_available || rawPipeNet == null || _netAvailableCapacityProp == null)
        {
            return 0f;
        }

        object? val = _netAvailableCapacityProp.GetValue(rawPipeNet);
        return val is float f && float.IsFinite(f) ? f : 0f;
    }

    internal static float DistributeAmongStorage(object? rawPipeNet, float amount)
    {
        if (!_available || rawPipeNet == null || _netDistributeMethod == null || _netStoragesField == null || amount <= 0f)
        {
            return 0f;
        }

        object? storages = _netStoragesField.GetValue(rawPipeNet);
        object?[] args = [amount, 0f, storages, false]; // allowOverflow = false
        _netDistributeMethod.Invoke(rawPipeNet, args);
        return args[1] is float stored && float.IsFinite(stored) ? stored : 0f;
    }

    internal static float DrawAmongStorage(object? rawPipeNet, float amount)
    {
        if (!_available || rawPipeNet == null || _netDrawMethod == null || _netStoragesField == null || amount <= 0f)
        {
            return 0f;
        }

        object? storages = _netStoragesField.GetValue(rawPipeNet);
        object?[] args = [amount, 0f, storages, false]; // drawFromOverflow = false
        _netDrawMethod.Invoke(rawPipeNet, args);
        return args[1] is float drawn && float.IsFinite(drawn) ? drawn : 0f;
    }

    private static bool TryBuildHandleFromComp(ThingComp comp, out PipeNetHandle handle)
    {
        handle = default;
        object? props = _compPropsProp?.GetValue(comp);
        if (props == null)
        {
            return false;
        }

        Def? pipeNetDef = _propsPipeNetField?.GetValue(props) as Def;
        if (pipeNetDef == null || !RegisteredNets.TryGetValue(pipeNetDef.defName, out (string LiquidDefName, bool IsRefrigerated) mapping))
        {
            return false;
        }

        object? rawNet = _compPipeNetProp?.GetValue(comp);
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
            Type? compResourceStorageType = GenTypes.GetTypeInAnyAssembly("PipeSystem.CompResourceStorage");
            Type? compPropsType = GenTypes.GetTypeInAnyAssembly("PipeSystem.CompProperties_Resource");

            if (_compResourceType == null || pipeNetType == null || compResourceStorageType == null || compPropsType == null)
            {
                _available = false;
                return;
            }

            _compPipeNetProp = _compResourceType.GetProperty("PipeNet", InstanceAll);
            _compPropsProp = _compResourceType.GetProperty("Props", InstanceAll);
            _propsPipeNetField = compPropsType.GetField("pipeNet", InstanceAll);

            _netCurrentStoredMethod = pipeNetType.GetMethod("CurrentStored", InstanceAll, null, Type.EmptyTypes, null);
            _netAvailableCapacityProp = pipeNetType.GetProperty("AvailableCapacity", InstanceAll);
            _netStoragesField = pipeNetType.GetField("storages", InstanceAll);

            Type listStorageType = typeof(List<>).MakeGenericType(compResourceStorageType);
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

            _available = _compPipeNetProp != null
                && _compPropsProp != null
                && _propsPipeNetField != null
                && _netCurrentStoredMethod != null
                && _netAvailableCapacityProp != null
                && _netStoragesField != null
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
}
