using System;

namespace HumanTanker.Core;

/// <summary>
/// Pure domain rules for direct tank feeding, living-vat refueling, and the Multi-Feeder Manifold attachment (Issue #28).
/// Zero RimWorld/Verse dependencies so all combat, port-capacity, and speed contracts remain unit-testable.
/// </summary>
public static class DirectTankFeedRules
{
    public const int BaseExternalFeederPorts = 1;
    public const int MultiFeederTotalPorts = 3;
    public const int MultiFeederPortsWhileWorking = 2;

    public const float DefaultDirectFeedSpeedMultiplier = 2.5f;
    public const int MinDirectFeedTicks = 45;
    public const int MaxDirectFeedTicks = 240;

    /// <summary>
    /// Modest optimality bonus granted to pressurized direct-tank feeding over loose food of equal
    /// quality/preferability, reflecting faster ingestion without overriding Fine/Lavish meals or
    /// causing disliked/taboo/title-violating food substitutions.
    /// </summary>
    public const float PressurizedFeedOptimalityBonus = 15f;

    /// <summary>
    /// Computes how many external pawns may simultaneously feed directly from a tanker pawn.
    /// - Standard tank: 1 external feeder when idle, 0 while the tanker is actively working/using their tank.
    /// - Multi-Feeder Manifold: 3 external feeders when idle, or 2 while the tanker works/uses their tank.
    /// </summary>
    public static int ComputeMaxExternalFeeders(bool hasMultiFeeder, bool tankerUsingOwnTankOrWorking)
    {
        if (hasMultiFeeder)
        {
            return tankerUsingOwnTankOrWorking ? MultiFeederPortsWhileWorking : MultiFeederTotalPorts;
        }

        return tankerUsingOwnTankOrWorking ? 0 : BaseExternalFeederPorts;
    }

    public static bool CanClaimFeederPort(
        bool hasMultiFeeder,
        bool tankerUsingOwnTankOrWorking,
        int currentExternalFeederCount,
        bool alreadyClaimedByFeeder)
    {
        int maxPorts = ComputeMaxExternalFeeders(hasMultiFeeder, tankerUsingOwnTankOrWorking);
        if (maxPorts <= 0)
        {
            return false;
        }

        int safeCount = Math.Max(0, currentExternalFeederCount);
        return alreadyClaimedByFeeder ? safeCount <= maxPorts : safeCount < maxPorts;
    }

    /// <summary>
    /// Gates whether another pawn may use a tanker pawn as a direct feeding or refueling source.
    /// Strictly disallows drafted tanker pawns to protect combat responsiveness.
    /// </summary>
    public static bool CanUseTankerForExternalDirectAccess(
        bool samePawn,
        bool tankerSpawned,
        bool tankerDead,
        bool tankerDrafted,
        bool tankerHostileToActor,
        bool tankerInAggroMentalState,
        bool tankerPrisonBreaking,
        bool tankerActivelyMoving,
        bool hasTank)
    {
        if (samePawn
            || !tankerSpawned
            || tankerDead
            || tankerDrafted
            || tankerHostileToActor
            || tankerInAggroMentalState
            || tankerPrisonBreaking
            || tankerActivelyMoving
            || !hasTank)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// Computes faster pressurized feeding duration ticks relative to vanilla ingest duration.
    /// </summary>
    public static int ComputeDirectFeedDurationTicks(int vanillaIngestTicks, float speedMultiplier = DefaultDirectFeedSpeedMultiplier)
    {
        int baseTicks = Math.Max(MinDirectFeedTicks, vanillaIngestTicks);
        float mult = float.IsFinite(speedMultiplier) ? Math.Clamp(speedMultiplier, 1f, 5f) : DefaultDirectFeedSpeedMultiplier;
        int scaled = (int)MathF.Round(baseTicks / mult);
        return Math.Clamp(scaled, MinDirectFeedTicks, MaxDirectFeedTicks);
    }

    /// <summary>
    /// Returns true when a tanker pawn should gently hold stationary while external feeders are actively
    /// plugged into their tank. Never holds drafted, downed, mental-state, emergency-job, or player-forced pawns.
    /// </summary>
    public static bool ShouldHoldTankerStationary(
        int activeExternalFeederCount,
        bool tankerDead,
        bool tankerDrafted,
        bool tankerDowned,
        bool tankerInMentalState,
        bool tankerInEmergencyJob,
        bool tankerInPlayerForcedJob = false)
    {
        return activeExternalFeederCount > 0
            && !tankerDead
            && !tankerDrafted
            && !tankerDowned
            && !tankerInMentalState
            && !tankerInEmergencyJob
            && !tankerInPlayerForcedJob;
    }

    /// <summary>
    /// Returns true when a standard (non-Multi-Feeder) tanker with an already-engaged external feeder
    /// should briefly defer starting a new ordinary autonomous job until the active ~1.3s drink finishes.
    /// Multi-Feeder tankers, idle waits, player-forced orders, drafted pawns, mental states, and emergencies
    /// are never deferred.
    /// </summary>
    public static bool ShouldDeferNewJobForActiveStandardFeeder(
        bool hasMultiFeeder,
        int engagedExternalFeederCount,
        bool tankerDead,
        bool tankerDrafted,
        bool tankerDowned,
        bool tankerInMentalState,
        bool nextJobIsEmergency,
        bool nextJobIsPlayerForced,
        bool nextJobIsIdleWait)
    {
        return !hasMultiFeeder
            && engagedExternalFeederCount > 0
            && !tankerDead
            && !tankerDrafted
            && !tankerDowned
            && !tankerInMentalState
            && !nextJobIsEmergency
            && !nextJobIsPlayerForced
            && !nextJobIsIdleWait;
    }

    /// <summary>
    /// Returns true when pressurized direct-tank feeding beats a vanilla food source on FoodOptimality.
    /// </summary>
    public static bool ShouldPreferTankerOverVanillaFood(float tankerFoodOptimality, float vanillaFoodOptimality)
    {
        if (!float.IsFinite(tankerFoodOptimality) || !float.IsFinite(vanillaFoodOptimality))
        {
            return false;
        }

        return tankerFoodOptimality + PressurizedFeedOptimalityBonus > vanillaFoodOptimality;
    }

    public static bool CanDirectFeedTargetFromTank(
        bool samePawn,
        bool actorHasTank,
        bool targetSpawned,
        bool targetDead,
        bool targetDrafted,
        bool targetHostileToActor,
        bool targetNeedsFood,
        bool tankHasEdibleFoodForTarget)
    {
        return !samePawn
            && actorHasTank
            && targetSpawned
            && !targetDead
            && !targetDrafted
            && !targetHostileToActor
            && targetNeedsFood
            && tankHasEdibleFoodForTarget;
    }
}
