using System;

namespace HumanTanker.Core;

public readonly record struct ChemfuelExplosionSpec(
    bool ShouldDetonate,
    float FireRadius,
    int FireDamage,
    float ShrapnelRadius,
    int ShrapnelDamage);

public static class ChemfuelExplosionCalculator
{
    public const float VanillaBaseRadius = 1.1f;
    public const float VanillaRadiusPerUnit = 0.037f;

    public static bool ShouldDetonateOnHit(
        bool hasTank,
        int storedChemfuelUnits,
        bool isProjectileDamage,
        bool hitStomach,
        bool isDualTank,
        bool hitOccupiedKidneySlot)
    {
        if (!hasTank || storedChemfuelUnits <= 0 || !isProjectileDamage)
        {
            return false;
        }

        return hitStomach || (isDualTank && hitOccupiedKidneySlot);
    }

    public static ChemfuelExplosionSpec ComputeExplosion(
        TankSettingsModel settings,
        int storedChemfuelUnits,
        bool hasCompressionValve)
    {
        if (storedChemfuelUnits <= 0)
        {
            return new ChemfuelExplosionSpec(false, 0f, 0, 0f, 0);
        }

        float compMult = hasCompressionValve
            ? Math.Clamp(settings.CompressedChemfuelExplosionMultiplier, 1f, 2f)
            : 1f;

        // Matches RimWorld 1.7 CompExplosive.ExplosiveRadius(): baseRadius + Sqrt((stackCount - 1) * expandPerStack)
        float vanillaRadius = VanillaBaseRadius + MathF.Sqrt(Math.Max(0, storedChemfuelUnits - 1) * VanillaRadiusPerUnit);
        float maxRadius = Math.Clamp(settings.ChemfuelExplosionMaxRadius, 2f, 15f);
        float fireRadius = Math.Clamp(vanillaRadius * compMult, VanillaBaseRadius, maxRadius);

        float rawDamage = (15f + MathF.Min(60f, storedChemfuelUnits * 0.20f)) * compMult;
        int fireDamage = Math.Clamp((int)MathF.Round(rawDamage), 15, 120);

        float shrapnelExtra = Math.Clamp(settings.BoneShrapnelExtraRadius, 0f, 5f);
        float shrapnelRadius = fireRadius + shrapnelExtra;
        int shrapnelDamage = Math.Clamp((int)MathF.Round(fireDamage * 0.45f), 8, 45);

        return new ChemfuelExplosionSpec(true, fireRadius, fireDamage, shrapnelRadius, shrapnelDamage);
    }
}
