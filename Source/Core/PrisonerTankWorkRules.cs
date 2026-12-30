namespace HumanTanker.Core;

/// <summary>
/// Mirrors PrisonExpanded.Regime.RegimePhase enum values (ZIPender.PrisonExpanded)
/// so regime gating logic stays pure and unit-testable with zero mod dependencies.
/// </summary>
public enum PrisonExpandedRegimePhase
{
    Lockup = 0,
    Sleep = 1,
    Eat = 2,
    Work = 3,
    Yard = 4,
    Free = 5,
    Wash = 6
}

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

    /// <summary>
    /// Determines whether a prisoner may perform Human Tanker work under Prison Expanded's regime system.
    /// Unmanaged (vanilla) prisoners always pass unless active in a penal squad; managed prisoners in a
    /// painted prison only perform tank work during Work or Free phases when not confined.
    /// </summary>
    public static bool AllowsTankWorkInPrisonExpanded(
        bool isManagedPrisoner,
        bool isConfined,
        int regimePhaseValue,
        bool isPenalActive)
    {
        if (isPenalActive || isConfined)
        {
            return false;
        }

        if (!isManagedPrisoner)
        {
            return true;
        }

        return regimePhaseValue == (int)PrisonExpandedRegimePhase.Work
            || regimePhaseValue == (int)PrisonExpandedRegimePhase.Free;
    }
}
