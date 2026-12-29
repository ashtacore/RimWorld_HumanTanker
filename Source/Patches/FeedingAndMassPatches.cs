using HarmonyLib;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Mod;
using RimWorld;
using Verse;

namespace HumanTanker.Patches;

[HarmonyPatch(typeof(Thing), nameof(Thing.Ingested), typeof(Pawn), typeof(float))]
public static class Patch_Thing_Ingested_FeedingEfficiency
{
    public static void Postfix(Pawn ingester, ref float __result, bool __runOriginal)
    {
        if (!__runOriginal || __result <= 0f || ingester == null)
        {
            return;
        }

        if (!TankUtility.HasTank(ingester))
        {
            return;
        }

        __result = TankMath.ComputeEffectiveNutrition(
            HumanTankerMod.Settings,
            __result,
            TankUtility.IsAutoFeedContext);
    }
}

[HarmonyPatch(typeof(MassUtility), nameof(MassUtility.GearAndInventoryMass), typeof(Pawn))]
public static class Patch_MassUtility_GearAndInventoryMass
{
    public static void Postfix(Pawn p, ref float __result, bool __runOriginal)
    {
        if (!__runOriginal || p == null)
        {
            return;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(p);
        if (tank == null || tank.StoredLiters <= 0f)
        {
            return;
        }

        __result += TankMath.ComputeCaravanMassContribution(HumanTankerMod.Settings, tank.StoredLiters);
    }
}
