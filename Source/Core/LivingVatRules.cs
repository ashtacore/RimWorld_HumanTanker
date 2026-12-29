namespace HumanTanker.Core;

public enum VentTarget
{
    ChamberA,
    ChamberB,
    Both
}

public static class LivingVatRules
{
    public static bool CanEmergencyVent(
        bool isPlayerControlledOrPrisoner,
        bool isDead,
        bool isSpawnedOnMap,
        bool hasStoredFluid)
    {
        return isPlayerControlledOrPrisoner && !isDead && isSpawnedOnMap && hasStoredFluid;
    }

    public static bool CanDrawFromLivingVat(
        bool samePawn,
        bool sourceHasTank,
        bool sourceIsDead,
        bool sourceIsHostile,
        bool sourceIsActivelyMoving,
        int sourcePriority,
        int destinationPriority)
    {
        if (samePawn || !sourceHasTank || sourceIsDead || sourceIsHostile || sourceIsActivelyMoving)
        {
            return false;
        }

        return destinationPriority > sourcePriority;
    }
}
