using System;
using System.Reflection;
using HarmonyLib;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Mod;
using HumanTanker.Patches;
using Verse;

namespace HumanTanker.Integrations;

/// <summary>
/// Soft zero-dependency integration for Equal Milking (akaster.equalmilking):
/// 1. Registers EM_MilkNet and EM_HumanMilkNet with PipeSystemBridge.
/// 2. Dynamically hooks EqualMilking.CompEquallyMilkable.Gathered(Pawn doer, Building_Milking machine)
///    so hand-milking by a tanker pawn routes produced milk directly into the tank while always
///    allowing Drain() to run and leaving piped milking machines untouched.
/// </summary>
public static class EqualMilkingIntegration
{
    public static bool IsPatched { get; private set; }

    public static void RegisterPipeNets()
    {
        PipeSystemBridge.RegisterPipeNetMapping("EM_MilkNet", "Milk", isRefrigerated: true);
        PipeSystemBridge.RegisterPipeNetMapping("EM_HumanMilkNet", "EM_HumanMilk", isRefrigerated: true);
    }

    public static void ApplyIfLoaded(Harmony harmony)
    {
        RegisterPipeNets();

        try
        {
            Type? compType = GenTypes.GetTypeInAnyAssembly("EqualMilking.CompEquallyMilkable");
            Type? machineType = GenTypes.GetTypeInAnyAssembly("EqualMilking.Building_Milking");
            if (compType == null || machineType == null)
            {
                return;
            }

            MethodInfo? target = AccessTools.Method(compType, "Gathered", [typeof(Pawn), machineType]);
            if (target == null)
            {
                HumanTankerLog.Warning("Equal Milking detected, but CompEquallyMilkable.Gathered(Pawn, Building_Milking) was not found; skipping Equal Milking direct capture hook.");
                return;
            }

            MethodInfo? prefix = AccessTools.Method(typeof(EqualMilkingIntegration), nameof(Gathered_Prefix));
            MethodInfo? finalizer = AccessTools.Method(typeof(EqualMilkingIntegration), nameof(Gathered_Finalizer));
            if (prefix == null || finalizer == null)
            {
                return;
            }

            harmony.Patch(
                target,
                prefix: new HarmonyMethod(prefix),
                finalizer: new HarmonyMethod(finalizer));
            IsPatched = true;
            HumanTankerLog.Debug("Equal Milking soft integration patched CompEquallyMilkable.Gathered cleanly.");
        }
        catch (Exception ex)
        {
            IsPatched = false;
            HumanTankerLog.Warning($"Equal Milking soft integration failed to patch safely; core patches remain active. Details: {ex.Message}");
        }
    }

    private static void Gathered_Prefix(Pawn doer, object? machine, out IDisposable? __state)
    {
        __state = null;
        if (doer == null)
        {
            return;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(doer);
        if (EqualMilkingRules.ShouldCaptureEqualMilkingYield(
                hasTank: tank != null,
                isMachineMilking: machine != null,
                milkAllowedByTank: true, // Per-item filter enforced inside Patch_GenPlace_DirectCaptureIntercept
                remainingCapacityLiters: tank?.RemainingEffectiveCapacityLiters ?? 0f))
        {
            __state = DirectCaptureContext.Enter(doer);
        }
    }

    private static void Gathered_Finalizer(IDisposable? __state)
    {
        __state?.Dispose();
    }
}
