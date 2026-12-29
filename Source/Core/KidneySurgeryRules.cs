namespace HumanTanker.Core;

public enum KidneySide
{
    Left,
    Right
}

public readonly record struct KidneySurgeryDecision(
    bool Allowed,
    bool WillHarvestNaturalKidney,
    string? BlockReason);

public static class KidneySurgeryRules
{
    public static KidneySurgeryDecision EvaluateDualTankSurgery(
        bool hasLeftKidney,
        bool hasRightKidney,
        KidneySide targetSide,
        bool alreadyHasDualTank)
    {
        if (alreadyHasDualTank)
        {
            return new KidneySurgeryDecision(false, false, "Pawn already has a Dual Tank installed.");
        }

        bool targetIntact = targetSide == KidneySide.Left ? hasLeftKidney : hasRightKidney;
        bool otherIntact = targetSide == KidneySide.Left ? hasRightKidney : hasLeftKidney;

        if (!otherIntact)
        {
            return new KidneySurgeryDecision(
                false,
                false,
                "Cannot install Dual Tank on this side because the pawn would be left with zero kidneys.");
        }

        return new KidneySurgeryDecision(true, targetIntact, null);
    }
}
