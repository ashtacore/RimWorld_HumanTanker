using System;
using System.Collections.Generic;
using HarmonyLib;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Mod;
using RimWorld;
using Verse;

namespace HumanTanker.Patches;

[HarmonyPatch(typeof(DamageWorker_AddInjury), "ApplyDamageToPart", typeof(DamageInfo), typeof(Pawn), typeof(DamageWorker.DamageResult))]
public static class Patch_DamageWorker_ChemfuelDetonation
{
    [ThreadStatic]
    private static bool _detonating;

    public static void Postfix(DamageInfo dinfo, Pawn pawn, DamageWorker.DamageResult result, bool __runOriginal)
    {
        if (!__runOriginal || _detonating || pawn == null || pawn.Dead || !pawn.Spawned || pawn.Map == null || result == null || result.totalDamageDealt <= 0f)
        {
            return;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null)
        {
            return;
        }

        int chemfuelUnits = tank.CountStored(ThingDefOf.Chemfuel);
        if (chemfuelUnits <= 0)
        {
            return;
        }

        bool isProjectile = dinfo.Def != null
            && (dinfo.Def == DamageDefOf.Bullet
                || dinfo.Def.isRanged
                || dinfo.Weapon?.IsRangedWeapon == true);

        BodyPartRecord? hitPart = dinfo.HitPart ?? result.LastHitPart;
        bool hitStomach = hitPart != null && (hitPart == tank.Part || hitPart.def == HumanTankerDefOf.Stomach);
        bool hitOccupiedKidney = tank.IsDualTank
            && hitPart != null
            && pawn.health?.hediffSet?.HasHediff(HumanTankerDefOf.HumanTanker_DualTankKidneyCavity, hitPart) == true;

        if (!ChemfuelExplosionCalculator.ShouldDetonateOnHit(
                hasTank: true,
                storedChemfuelUnits: chemfuelUnits,
                isProjectileDamage: isProjectile,
                hitStomach: hitStomach,
                isDualTank: tank.IsDualTank,
                hitOccupiedKidneySlot: hitOccupiedKidney))
        {
            return;
        }

        ChemfuelExplosionSpec spec = ChemfuelExplosionCalculator.ComputeExplosion(
            HumanTankerMod.Settings,
            chemfuelUnits,
            tank.HasCompressionValve);

        if (!spec.ShouldDetonate)
        {
            return;
        }

        IntVec3 pos = pawn.Position;
        Map map = pawn.Map;
        bool hasCompression = tank.HasCompressionValve;

        _detonating = true;
        try
        {
            // Destroy stored liquid & attachments so nothing salvageable drops on death
            tank.DestroyContentsAndAttachmentsForDetonation();

            // Destroy every body part and remove every prosthetic/implant for post-mortem harvesting mod compatibility
            DestroyAllOrgansAndProsthetics(pawn);

            if (!pawn.Dead)
            {
                pawn.Kill(dinfo);
            }

            // Primary chemfuel fireball
            ThingDef? fuelFilth = DefDatabase<ThingDef>.GetNamedSilentFail("Filth_Fuel");
            GenExplosion.DoExplosion(
                center: pos,
                map: map,
                radius: spec.FireRadius,
                damType: DamageDefOf.Flame,
                instigator: pawn,
                damAmount: spec.FireDamage,
                preExplosionSpawnThingDef: fuelFilth,
                preExplosionSpawnChance: fuelFilth != null ? 0.65f : 0f,
                preExplosionSpawnThingCount: 1,
                chanceToStartFire: 0.50f);

            // Secondary wider bone shrapnel burst
            if (spec.ShrapnelRadius > 0f && spec.ShrapnelDamage > 0)
            {
                GenExplosion.DoExplosion(
                    center: pos,
                    map: map,
                    radius: spec.ShrapnelRadius,
                    damType: DamageDefOf.Cut,
                    instigator: pawn,
                    damAmount: spec.ShrapnelDamage,
                    damageFalloff: true,
                    doSoundEffects: false);
            }

            HumanTankerLog.Debug($"Chemfuel tank detonation on {pawn.LabelShort} ({chemfuelUnits} fuel, compressed={hasCompression}, fireR={spec.FireRadius:F1}, shrapnelR={spec.ShrapnelRadius:F1}).");
        }
        finally
        {
            _detonating = false;
        }
    }

    private static void DestroyAllOrgansAndProsthetics(Pawn pawn)
    {
        if (pawn.health?.hediffSet == null)
        {
            return;
        }

        // Remove all added parts and implants without surgical drop
        List<Hediff> existing = new(pawn.health.hediffSet.hediffs);
        for (int i = 0; i < existing.Count; i++)
        {
            Hediff h = existing[i];
            if (h is Hediff_AddedPart or Hediff_Implant)
            {
                pawn.health.RemoveHediff(h);
            }
        }

        // Mark every non-core body part as missing (100% destroyed) so post-mortem organ harvesting finds 0 salvageable parts
        BodyPartRecord corePart = pawn.RaceProps.body.corePart;
        HediffDef? shreddedDef = DefDatabase<HediffDef>.GetNamedSilentFail("Shredded");
        List<BodyPartRecord> parts = pawn.RaceProps.body.AllParts;
        for (int i = 0; i < parts.Count; i++)
        {
            BodyPartRecord part = parts[i];
            if (part == corePart || pawn.health.hediffSet.PartIsMissing(part))
            {
                continue;
            }

            Hediff_MissingPart missing = (Hediff_MissingPart)HediffMaker.MakeHediff(HediffDefOf.MissingBodyPart, pawn, part);
            missing.lastInjury = shreddedDef;
            missing.IsFresh = true;
            pawn.health.AddHediff(missing, part);
        }
    }
}
