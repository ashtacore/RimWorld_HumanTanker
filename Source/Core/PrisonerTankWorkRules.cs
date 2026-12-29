namespace HumanTanker.Core;

public static class PrisonerTankWorkRules
{
    public static bool CanPrisonerDoTankWork(
        bool isPrisonerOfColony,
        bool hasTank,
        bool isDead,
        bool isDowned,
        bool inMentalState,
        bool isPrisonBreaking,
        bool shouldSeekMedicalRest,
        bool isAwake,
        bool capableOfManipulation)
    {
        return isPrisonerOfColony
            && hasTank
            && !isDead
            && !isDowned
            && !inMentalState
            && !isPrisonBreaking
            && !shouldSeekMedicalRest
            && isAwake
            && capableOfManipulation;
    }

    public static bool ShouldAttemptDispenseFirst(float storedLiters, bool hasReachableBetterStorage)
    {
        return storedLiters > 0f && hasReachableBetterStorage;
    }
}
