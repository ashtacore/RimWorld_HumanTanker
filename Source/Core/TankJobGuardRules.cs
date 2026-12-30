namespace HumanTanker.Core;

/// <summary>
/// Pure mid-job FailOn decision rules shared across Human Tanker JobDrivers and WorkGivers.
/// Zero RimWorld/Verse dependencies so all guards stay deterministically unit-testable.
/// </summary>
public static class TankJobGuardRules
{
    public static bool IsVatTargetUsable(
        bool isSpawned,
        bool isDead,
        bool isDrafted,
        bool isHostileToActor,
        bool isInAggroMentalState,
        bool isPrisonBreaking,
        bool hasTank)
    {
        if (!isSpawned || isDead || isDrafted || !hasTank)
        {
            return false;
        }

        if (isHostileToActor || isInAggroMentalState || isPrisonBreaking)
        {
            return false;
        }

        return true;
    }

    public static bool IsFillTargetValidMidJob(
        bool existsAndSpawned,
        bool isDestroyed,
        bool isForbiddenForActor,
        bool isBurning,
        int tankCanAddUnits)
    {
        return existsAndSpawned
            && !isDestroyed
            && !isForbiddenForActor
            && !isBurning
            && tankCanAddUnits > 0;
    }

    public static bool IsDispenseDestinationValidMidJob(
        bool cellIsValid,
        bool isForbiddenForActor,
        bool hasStaticFire,
        bool destinationAcceptsFluid,
        int dispenseUnitsAvailable)
    {
        return cellIsValid
            && !isForbiddenForActor
            && !hasStaticFire
            && destinationAcceptsFluid
            && dispenseUnitsAvailable > 0;
    }

    public static bool IsRefuelTargetValidMidJob(
        bool existsAndSpawned,
        bool isDestroyed,
        bool isForbiddenForActor,
        bool isBurning,
        bool isHostileToActor,
        bool matchesExpectedFaction,
        bool isFull,
        bool autoRefuelAllowed,
        bool allowedWhenNotEmpty,
        bool hasMatchingFuel,
        bool isAtomicFueling,
        int availableTankFuel,
        int fuelNeeded)
    {
        if (!existsAndSpawned
            || isDestroyed
            || isForbiddenForActor
            || isBurning
            || isHostileToActor
            || !matchesExpectedFaction
            || isFull
            || !autoRefuelAllowed
            || !allowedWhenNotEmpty)
        {
            return false;
        }

        if (!hasMatchingFuel || availableTankFuel <= 0 || fuelNeeded <= 0)
        {
            return false;
        }

        return !isAtomicFueling || availableTankFuel >= fuelNeeded;
    }

    public static bool IsPipeBuildingValidForActor(
        bool existsAndSpawned,
        bool isDestroyed,
        bool isForbiddenForActor,
        bool isBurning,
        bool isOperational,
        bool matchesExpectedFaction)
    {
        return existsAndSpawned
            && !isDestroyed
            && !isForbiddenForActor
            && !isBurning
            && isOperational
            && matchesExpectedFaction;
    }
}
