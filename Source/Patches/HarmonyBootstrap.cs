using System;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HumanTanker.Integrations;
using HumanTanker.Mod;
using Verse;

namespace HumanTanker.Patches;

[StaticConstructorOnStartup]
public static class HarmonyBootstrap
{
    public const string HarmonyId = "ashtacore.humantanker";

    public static bool PatchesApplied { get; private set; }

    static HarmonyBootstrap()
    {
        try
        {
            ApplyPatches();
        }
        catch (Exception ex)
        {
            PatchesApplied = false;
            HumanTankerLog.Error($"Harmony 3 initialization failed; non-patch features remain active. Details: {ex}");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ApplyPatches()
    {
        int? majorVersion = typeof(Harmony).Assembly.GetName().Version?.Major;
        if (majorVersion != 3)
        {
            PatchesApplied = false;
            HumanTankerLog.Warning($"Expected Harmony major version 3 but found '{majorVersion?.ToString() ?? "unknown"}'; skipping Harmony patches.");
            return;
        }

        Harmony harmony = new(HarmonyId);
        harmony.PatchAll(typeof(HarmonyBootstrap).Assembly);
        EqualMilkingIntegration.ApplyIfLoaded(harmony);
        PatchesApplied = true;
        HumanTankerLog.Debug("Harmony 3 patches initialized.");
    }
}
