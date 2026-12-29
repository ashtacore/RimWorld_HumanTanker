namespace HumanTanker.Core;

public static class PrisonerTankWorkRules
{
    public static bool CanPrisonerDoTankWork(
        bool isPrisonerOfColony,
        bool isOnPlayerHomeMap,
        bool isReleased,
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
            && isOnPlayerHomeMap
            && !isReleased
            && hasTank
            && !isDead
            && !isDowned
            && !inMentalState
            && !isPrisonBreaking
            && !shouldSeekMedicalRest
            && isAwake
            && capableOfManipulation;
    }
}
