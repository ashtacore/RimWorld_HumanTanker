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

    public sealed class HitPreState
    {
        public Hediff_HumanTank Tank = null!;
        public int ChemfuelTotal;
        public int ChemfuelChamberA;
        public int ChemfuelChamberB;
        public bool IsDualTank;
        public bool ChambersLinked;
        public bool HasCompressionValve;
        public bool IsProjectileDamage;
        public BodyPartRecord? StomachPart;
        public BodyPartRecord? OccupiedKidneyPart;
        public IntVec3 Position;
        public Map Map = null!;
        public float PreDamageTotal;
        public bool Detonated;
    }

    public static void Prefix(DamageInfo dinfo, Pawn pawn, DamageWorker.DamageResult result, out HitPreState? __state)
    {
        __state = null;
        if (_detonating || pawn == null || pawn.Dead || !pawn.Spawned || pawn.Map == null || result == null)
        {
            return;
        }

        // Capture pre-armor DamageDef so armor-downgraded bullets still count, while melee rifle-butt strikes do not
        bool isProjectile = dinfo.Def != null && (dinfo.Def == DamageDefOf.Bullet || dinfo.Def.isRanged);
        if (!isProjectile)
        {
            return;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null)
        {
            return;
        }

        int totalFuel = tank.CountStored(ThingDefOf.Chemfuel);
        if (totalFuel <= 0)
        {
            return;
        }

        BodyPartRecord? occupiedKidney = null;
        if (tank.IsDualTank && pawn.health?.hediffSet != null)
        {
            Hediff? cavity = pawn.health.hediffSet.GetFirstHediffOfDef(HumanTankerDefOf.HumanTanker_DualTankKidneyCavity);
            occupiedKidney = cavity?.Part;
        }

        // Defer PostRemoved() floor drain until Postfix/Finalizer decides whether this shot detonates
        tank.DeferDrainOnRemoval = true;

        __state = new HitPreState
        {
            Tank = tank,
            ChemfuelTotal = totalFuel,
            ChemfuelChamberA = CountDef(tank.ChamberA, ThingDefOf.Chemfuel),
            ChemfuelChamberB = tank.IsDualTank ? CountDef(tank.ChamberB, ThingDefOf.Chemfuel) : 0,
            IsDualTank = tank.IsDualTank,
            ChambersLinked = tank.ChambersLinked,
            HasCompressionValve = tank.HasCompressionValve,
            IsProjectileDamage = true,
            StomachPart = tank.Part,
            OccupiedKidneyPart = occupiedKidney,
            Position = pawn.Position,
            Map = pawn.Map,
            PreDamageTotal = result.totalDamageDealt
        };
    }

    public static void Postfix(DamageInfo dinfo, Pawn pawn, DamageWorker.DamageResult result, bool __runOriginal, HitPreState? __state)
    {
        if (!__runOriginal || _detonating || __state == null || pawn == null || result == null)
        {
            return;
        }

        if (result.totalDamageDealt <= __state.PreDamageTotal)
        {
            return;
        }

        BodyPartRecord? hitPart = dinfo.HitPart;
        if (hitPart == null)
        {
            return;
        }

        bool hitStomach = hitPart == __state.StomachPart || hitPart.def == HumanTankerDefOf.Stomach;
        bool hitOccupiedKidney = __state.IsDualTank && __state.OccupiedKidneyPart != null && hitPart == __state.OccupiedKidneyPart;

        // For unlinked Dual Tanks, only detonate if the hit chamber actually holds Chemfuel
        int relevantFuel = __state.ChemfuelTotal;
        if (__state.IsDualTank && !__state.ChambersLinked)
        {
            if (hitStomach && __state.ChemfuelChamberA <= 0)
            {
                hitStomach = false;
            }

            if (hitOccupiedKidney && __state.ChemfuelChamberB <= 0)
            {
                hitOccupiedKidney = false;
            }
        }

        if (!ChemfuelExplosionCalculator.ShouldDetonateOnHit(
                hasTank: true,
                storedChemfuelUnits: relevantFuel,
                isProjectileDamage: __state.IsProjectileDamage,
                hitStomach: hitStomach,
                isDualTank: __state.IsDualTank,
                hitOccupiedKidneySlot: hitOccupiedKidney))
        {
            return;
        }

        ChemfuelExplosionSpec spec = ChemfuelExplosionCalculator.ComputeExplosion(
            HumanTankerMod.Settings,
            relevantFuel,
            __state.HasCompressionValve);

        if (!spec.ShouldDetonate)
        {
            return;
        }

        __state.Detonated = true;
        _detonating = true;
        try
        {
            // Destroy stored liquid & attachments so nothing salvageable drops on death
            __state.Tank.DestroyContentsAndAttachmentsForDetonation();

            // Kill pawn with original DamageInfo first to preserve killer/weapon attribution
            if (!pawn.Dead)
            {
                pawn.Kill(dinfo);
            }

            // Destroy every body part and remove every prosthetic/implant for post-mortem harvesting mod compatibility
            DestroyAllOrgansAndProsthetics(pawn);

            Thing instigator = dinfo.Instigator ?? pawn;
            ThingDef? fuelFilth = DefDatabase<ThingDef>.GetNamedSilentFail("Filth_Fuel");
            GenExplosion.DoExplosion(
                center: __state.Position,
                map: __state.Map,
                radius: spec.FireRadius,
                damType: DamageDefOf.Flame,
                instigator: instigator,
                damAmount: spec.FireDamage,
                preExplosionSpawnThingDef: fuelFilth,
                preExplosionSpawnChance: fuelFilth != null ? 0.65f : 0f,
                preExplosionSpawnThingCount: 1,
                chanceToStartFire: 0.50f);

            if (spec.ShrapnelRadius > 0f && spec.ShrapnelDamage > 0)
            {
                GenExplosion.DoExplosion(
                    center: __state.Position,
                    map: __state.Map,
                    radius: spec.ShrapnelRadius,
                    damType: DamageDefOf.Cut,
                    instigator: instigator,
                    damAmount: spec.ShrapnelDamage,
                    damageFalloff: true,
                    doSoundEffects: false);
            }

            HumanTankerLog.Debug($"Chemfuel tank detonation on {pawn.LabelShort} ({relevantFuel} fuel, compressed={__state.HasCompressionValve}, fireR={spec.FireRadius:F1}, shrapnelR={spec.ShrapnelRadius:F1}).");
        }
        finally
        {
            _detonating = false;
        }
    }

    public static void Finalizer(Pawn pawn, HitPreState? __state)
    {
        if (__state == null)
        {
            return;
        }

        __state.Tank.DeferDrainOnRemoval = false;

        // If the tank was removed during non-detonating damage, drain its deferred contents now
        if (!__state.Detonated && pawn?.health?.hediffSet?.hediffs.Contains(__state.Tank) == false && __state.Tank.StoredLiters > 0f)
        {
            __state.Tank.DrainAllToMap();
        }
    }

    private static int CountDef(ThingOwner<Thing> owner, ThingDef def)
    {
        int total = 0;
        for (int i = 0; i < owner.Count; i++)
        {
            if (owner[i] != null && !owner[i].Destroyed && owner[i].def == def)
            {
                total += owner[i].stackCount;
            }
        }

        return total;
    }

    private static void DestroyAllOrgansAndProsthetics(Pawn pawn)
    {
        if (pawn.health?.hediffSet == null)
        {
            return;
        }

        // Remove all added parts, implants, mechanitor/psylink/modded implants without surgical drop
        List<Hediff> existing = new(pawn.health.hediffSet.hediffs);
        for (int i = 0; i < existing.Count; i++)
        {
            Hediff h = existing[i];
            if (!pawn.health.hediffSet.hediffs.Contains(h))
            {
                continue;
            }

            if (h is Hediff_AddedPart or Hediff_Implant
                || h.def.countsAsAddedPartOrImplant
                || h.def.spawnThingOnRemoved != null)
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
