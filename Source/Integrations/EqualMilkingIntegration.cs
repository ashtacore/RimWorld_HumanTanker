using System;
using System.Reflection;
using HarmonyLib;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Mod;
using HumanTanker.Patches;
using RimWorld;
using Verse;

namespace HumanTanker.Integrations;

/// <summary>
/// Soft zero-dependency integration for Equal Milking (akaster.equalmilking):
/// 1. Registers EM_MilkNet and EM_HumanMilkNet with PipeSystemBridge.
/// 2. Dynamically hooks EqualMilking.CompEquallyMilkable.Gathered(Pawn doer, Building_Milking machine)
///    so hand-milking by a tanker pawn routes produced milk directly into the tank while always
///    allowing Drain() to run and leaving piped milking machines untouched.
/// 3. Dynamically hooks EqualMilking.WorkGiver_EquallyMilk.HasJobOnThing(Pawn, Thing, bool)
///    (covering both WorkGiver_EquallyMilk and WorkGiver_EquallyMilkEntity) so matched milk tankers
///    receive soft work prioritization when Equal Milking replaces vanilla WorkGiver_Milk.
/// </summary>
public static class EqualMilkingIntegration
{
    private static readonly Func<CompHasGatherableBodyResource, ThingDef?>? ResourceDefGetter =
        CreateResourceDefGetter();
    private static Type? _compEquallyMilkableType;
    private static Func<Pawn, Pawn, bool, bool>? _ideoMilkerWillingTo;

    public static bool IsPatched { get; private set; }
    public static bool IsWorkGiverPatched { get; private set; }

    public static void RegisterPipeNets()
    {
        PipeSystemBridge.RegisterPipeNetMapping("EM_MilkNet", "Milk", isRefrigerated: true);
        PipeSystemBridge.RegisterPipeNetMapping("EM_HumanMilkNet", "EM_HumanMilk", isRefrigerated: true);
    }

    public static void ApplyIfLoaded(Harmony harmony)
    {
        RegisterPipeNets();
        PatchGathered(harmony);
        PatchWorkGiverEquallyMilk(harmony);
    }

    private static void PatchGathered(Harmony harmony)
    {
        try
        {
            Type? compType = GenTypes.GetTypeInAnyAssembly("EqualMilking.CompEquallyMilkable");
            Type? machineType = GenTypes.GetTypeInAnyAssembly("EqualMilking.Building_Milking");
            _compEquallyMilkableType = compType;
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

    private static void PatchWorkGiverEquallyMilk(Harmony harmony)
    {
        try
        {
            Type? workGiverType = GenTypes.GetTypeInAnyAssembly("EqualMilking.WorkGiver_EquallyMilk");
            if (workGiverType == null)
            {
                return;
            }

            MethodInfo? target = AccessTools.Method(workGiverType, "HasJobOnThing", [typeof(Pawn), typeof(Thing), typeof(bool)]);
            MethodInfo? postfix = AccessTools.Method(typeof(EqualMilkingIntegration), nameof(EquallyMilk_HasJobOnThing_Postfix));
            if (target == null || postfix == null)
            {
                HumanTankerLog.Warning("Equal Milking detected, but WorkGiver_EquallyMilk.HasJobOnThing(Pawn, Thing, bool) was not found; skipping Equal Milking tanker preference hook.");
                return;
            }

            // Optional Ideology willingness guard matching WorkGiver_EquallyMilk.HasJobOnThing
            Type? ideoHooksType = GenTypes.GetTypeInAnyAssembly("EqualMilking.Helpers.IdeoHooks");
            MethodInfo? willingMethod = ideoHooksType != null
                ? AccessTools.Method(ideoHooksType, "MilkerWillingTo", [typeof(Pawn), typeof(Pawn), typeof(bool)])
                : null;
            if (willingMethod != null && willingMethod.IsStatic && willingMethod.ReturnType == typeof(bool))
            {
                _ideoMilkerWillingTo = (Func<Pawn, Pawn, bool, bool>)Delegate.CreateDelegate(
                    typeof(Func<Pawn, Pawn, bool, bool>), willingMethod);
            }

            harmony.Patch(target, postfix: new HarmonyMethod(postfix));
            IsWorkGiverPatched = true;
            HumanTankerLog.Debug("Equal Milking soft integration patched WorkGiver_EquallyMilk.HasJobOnThing cleanly.");
        }
        catch (Exception ex)
        {
            IsWorkGiverPatched = false;
            HumanTankerLog.Warning($"Equal Milking WorkGiver soft integration failed to patch safely; core patches remain active. Details: {ex.Message}");
        }
    }

    private static Func<CompHasGatherableBodyResource, ThingDef?>? CreateResourceDefGetter()
    {
        try
        {
            MethodInfo? getter = typeof(CompHasGatherableBodyResource)
                .GetProperty("ResourceDef", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                ?.GetGetMethod(nonPublic: true);
            return getter != null
                ? (Func<CompHasGatherableBodyResource, ThingDef?>)Delegate.CreateDelegate(
                    typeof(Func<CompHasGatherableBodyResource, ThingDef?>), getter)
                : null;
        }
        catch (Exception ex)
        {
            HumanTankerLog.Warning($"Failed to bind CompHasGatherableBodyResource.ResourceDef getter: {ex.Message}");
            return null;
        }
    }

    private static void EquallyMilk_HasJobOnThing_Postfix(WorkGiver __instance, Pawn pawn, Thing t, bool forced, ref bool __result, bool __runOriginal)
    {
        if (!__runOriginal || !__result || forced || pawn == null || t == null)
        {
            return;
        }

        Pawn? targetPawn = t as Pawn ?? t.TryGetComp<CompEntityHolder>()?.HeldPawn;
        if (targetPawn == null)
        {
            return;
        }

        CompMilkable? milkable = FindBestMilkableComp(targetPawn);
        if (milkable == null)
        {
            return;
        }

        ThingDef? milkDef = (ResourceDefGetter != null ? ResourceDefGetter(milkable) : null) ?? milkable.Props?.milkDef;
        if (milkDef == null)
        {
            return;
        }

        if (TankerWorkAffinity.ShouldDeferMilkWork(
                __instance,
                pawn,
                t,
                targetPawn,
                milkDef,
                forced,
                extraTankerPredicate: otherPawn => _ideoMilkerWillingTo == null || _ideoMilkerWillingTo(otherPawn, targetPawn, false)))
        {
            __result = false;
        }
    }

    private static CompMilkable? FindBestMilkableComp(Pawn targetPawn)
    {
        if (_compEquallyMilkableType != null && targetPawn.AllComps != null)
        {
            for (int i = 0; i < targetPawn.AllComps.Count; i++)
            {
                ThingComp comp = targetPawn.AllComps[i];
                if (comp != null && _compEquallyMilkableType.IsInstanceOfType(comp) && comp is CompMilkable emComp)
                {
                    return emComp;
                }
            }
        }

        return targetPawn.TryGetComp<CompMilkable>();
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
