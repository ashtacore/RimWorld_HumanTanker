using System.Collections.Generic;
using System.Reflection;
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
    public static void Postfix(Pawn pawn, ref float __result, bool __runOriginal)
    {
        if (!__runOriginal || pawn == null)
        {
            return;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null || tank.StoredLiters <= 0f)
        {
            return;
        }

        __result += TankMath.ComputeCaravanMassContribution(HumanTankerMod.Settings, tank.StoredLiters);
    }
}

[HarmonyPatch]
public static class Patch_ProtectDualTankKidneyCavity
{
    [HarmonyTargetMethods]
    public static IEnumerable<MethodBase> TargetMethods()
    {
        MethodInfo? remove = AccessTools.Method(typeof(Recipe_RemoveBodyPart), nameof(Recipe_RemoveBodyPart.GetPartsToApplyOn), new[] { typeof(Pawn), typeof(RecipeDef) });
        if (remove != null)
        {
            yield return remove;
        }

        MethodInfo? installArtificial = AccessTools.Method(typeof(Recipe_InstallArtificialBodyPart), nameof(Recipe_InstallArtificialBodyPart.GetPartsToApplyOn), new[] { typeof(Pawn), typeof(RecipeDef) });
        if (installArtificial != null)
        {
            yield return installArtificial;
        }

        MethodInfo? installNatural = AccessTools.Method(typeof(Recipe_InstallNaturalBodyPart), nameof(Recipe_InstallNaturalBodyPart.GetPartsToApplyOn), new[] { typeof(Pawn), typeof(RecipeDef) });
        if (installNatural != null)
        {
            yield return installNatural;
        }
    }

    [HarmonyPostfix]
    public static IEnumerable<BodyPartRecord> Postfix(IEnumerable<BodyPartRecord>? __result, Pawn pawn)
    {
        if (__result == null)
        {
            yield break;
        }

        if (pawn?.health?.hediffSet == null)
        {
            foreach (BodyPartRecord part in __result)
            {
                yield return part;
            }

            yield break;
        }

        foreach (BodyPartRecord part in __result)
        {
            if (!pawn.health.hediffSet.HasHediff(HumanTankerDefOf.HumanTanker_DualTankKidneyCavity, part))
            {
                yield return part;
            }
        }
    }
}
