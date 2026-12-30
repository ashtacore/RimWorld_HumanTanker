using System;
using System.Collections;
using System.Collections.Generic;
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
    private static PropertyInfo? _compPipeNetProp;
    private static PropertyInfo? _compPropsProp;
    private static FieldInfo? _propsPipeNetField;
    private static FieldInfo? _netStoragesField;
    private static MethodInfo? _netDistributeMethod;
    private static MethodInfo? _netDrawMethod;

    // CompResourceStorage live-transfer guards matching VEF's DrawAmongStorage / DistributeAmongStorage IL
    private static PropertyInfo? _storageAmountStoredProp;
    private static PropertyInfo? _storageAmountCanAcceptProp;
    private static FieldInfo? _storageMarkedForTransferField;
    private static PropertyInfo? _storageStunnedByEmpProp;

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
                object? rawNet = _compPipeNetProp?.GetValue(comp);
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
        List<PipeNetHandle> nets = new(2);
        if (!TryGetPipeNets(building, nets))
        {
            return false;
        }

        List<string> defNames = new(nets.Count);
        for (int i = 0; i < nets.Count; i++)
        {
            defNames.Add(nets[i].LiquidDef.defName);
        }

        int idx = EqualMilkingRules.SelectMatchingNetIndex(preferredLiquidDef?.defName, defNames);
        if (idx < 0 || idx >= nets.Count)
        {
            return false;
        }

        handle = nets[idx];
        return true;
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
        if (!_available || rawPipeNet == null || _netStoragesField == null || _storageAmountStoredProp == null)
        {
            return 0f;
        }

        if (_netStoragesField.GetValue(rawPipeNet) is not IList storages || storages.Count == 0)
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

            if (_storageStunnedByEmpProp?.GetValue(storage) is true)
            {
                continue;
            }

            if (_storageAmountStoredProp.GetValue(storage) is float amt && float.IsFinite(amt) && amt > 0f)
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
        if (!_available || rawPipeNet == null || _netStoragesField == null || _storageAmountCanAcceptProp == null)
        {
            return 0f;
        }

        if (_netStoragesField.GetValue(rawPipeNet) is not IList storages || storages.Count == 0)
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

            if (_storageMarkedForTransferField?.GetValue(storage) is true)
            {
                continue;
            }

            if (_storageAmountCanAcceptProp.GetValue(storage) is float cap && float.IsFinite(cap) && cap > 0f)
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

            if (_storageMarkedForTransferField?.GetValue(storage) is true)
            {
                continue;
            }

            if (_storageAmountStoredProp?.GetValue(storage) is float stored && (!float.IsFinite(stored) || stored <= 0f))
            {
                continue;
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
            _compResourceStorageType = GenTypes.GetTypeInAnyAssembly("PipeSystem.CompResourceStorage");
            _compConvertToThingType = GenTypes.GetTypeInAnyAssembly("PipeSystem.CompConvertToThing");
            Type? compPropsType = GenTypes.GetTypeInAnyAssembly("PipeSystem.CompProperties_Resource");

            if (_compResourceType == null || pipeNetType == null || _compResourceStorageType == null || compPropsType == null)
            {
                _available = false;
                return;
            }

            _compPipeNetProp = _compResourceType.GetProperty("PipeNet", InstanceAll);
            _compPropsProp = _compResourceType.GetProperty("Props", InstanceAll);
            _propsPipeNetField = compPropsType.GetField("pipeNet", InstanceAll);
            _netStoragesField = pipeNetType.GetField("storages", InstanceAll);

            _storageAmountStoredProp = _compResourceStorageType.GetProperty("AmountStored", InstanceAll);
            _storageAmountCanAcceptProp = _compResourceStorageType.GetProperty("AmountCanAccept", InstanceAll);
            _storageMarkedForTransferField = _compResourceStorageType.GetField("markedForTransfer", InstanceAll);
            _storageStunnedByEmpProp = _compResourceStorageType.GetProperty("StunnedByEMP", InstanceAll);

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

            _available = _compPipeNetProp != null
                && _compPropsProp != null
                && _propsPipeNetField != null
                && _netStoragesField != null
                && _storageAmountStoredProp != null
                && _storageAmountCanAcceptProp != null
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
