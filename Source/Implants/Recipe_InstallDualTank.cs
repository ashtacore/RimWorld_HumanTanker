using System.Collections.Generic;
using HumanTanker.Core;
using RimWorld;
using Verse;

namespace HumanTanker.Implants;

public abstract class Recipe_InstallDualTank : Recipe_InstallArtificialBodyPart
{
    protected abstract KidneySide TargetSide { get; }

    public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(Pawn pawn, RecipeDef recipe)
    {
        BodyPartRecord? left = TankUtility.GetKidneyRecord(pawn, KidneySide.Left);
        BodyPartRecord? right = TankUtility.GetKidneyRecord(pawn, KidneySide.Right);
        bool hasLeft = TankUtility.IsKidneyIntact(pawn, left);
        bool hasRight = TankUtility.IsKidneyIntact(pawn, right);
        bool alreadyDual = TankUtility.TryGetTank(pawn)?.IsDualTank == true;

        KidneySurgeryDecision decision = KidneySurgeryRules.EvaluateDualTankSurgery(
            hasLeft,
            hasRight,
            TargetSide,
            alreadyDual);

        if (!decision.Allowed)
        {
            yield break;
        }

        foreach (BodyPartRecord part in base.GetPartsToApplyOn(pawn, recipe))
        {
            yield return part;
        }
    }

    public override void ApplyOnPawn(
        Pawn pawn,
        BodyPartRecord part,
        Pawn billDoer,
        List<Thing> ingredients,
        Bill bill)
    {
        BodyPartRecord? left = TankUtility.GetKidneyRecord(pawn, KidneySide.Left);
        BodyPartRecord? right = TankUtility.GetKidneyRecord(pawn, KidneySide.Right);
        BodyPartRecord? targetKidney = TargetSide == KidneySide.Left ? left : right;

        KidneySurgeryDecision decision = KidneySurgeryRules.EvaluateDualTankSurgery(
            TankUtility.IsKidneyIntact(pawn, left),
            TankUtility.IsKidneyIntact(pawn, right),
            TargetSide,
            TankUtility.TryGetTank(pawn)?.IsDualTank == true);

        if (!decision.Allowed || targetKidney == null)
        {
            return;
        }

        bool isPartViolation = billDoer != null && !PawnGenerator.IsBeingGenerated(pawn) && IsViolationOnPawn(pawn, part, billDoer.Faction);
        bool isKidneyClean = decision.WillHarvestNaturalKidney && MedicalRecipesUtility.IsClean(pawn, targetKidney);
        bool isKidneyViolation = billDoer != null
            && decision.WillHarvestNaturalKidney
            && !PawnGenerator.IsBeingGenerated(pawn)
            && IsViolationOnPawn(pawn, targetKidney, billDoer.Faction);
        bool isViolation = isPartViolation || isKidneyViolation;

        if (billDoer != null && CheckSurgeryFail(billDoer, pawn, ingredients, part, bill))
        {
            return;
        }

        Hediff? previousAddedPart = pawn.health?.hediffSet?.GetDirectlyAddedPartFor(part);

        if (billDoer != null)
        {
            TaleRecorder.RecordTale(TaleDefOf.DidSurgery, billDoer, pawn);
        }

        // Preserve any prior stomach implant/organ via vanilla clean-spawn helper
        if (pawn.MapHeld != null)
        {
            MedicalRecipesUtility.RestorePartAndSpawnAllPreviousParts(pawn, part, pawn.PositionHeld, pawn.MapHeld);
        }

        // Handle chosen kidney slot: harvest natural kidney if intact, or reuse already-missing slot
        if (decision.WillHarvestNaturalKidney)
        {
            if (pawn.MapHeld != null)
            {
                MedicalRecipesUtility.SpawnNaturalPartIfClean(pawn, targetKidney, pawn.PositionHeld, pawn.MapHeld);
                MedicalRecipesUtility.SpawnThingsFromHediffs(pawn, targetKidney, pawn.PositionHeld, pawn.MapHeld);
            }

            if (billDoer != null && isKidneyClean && isKidneyViolation && targetKidney.def.spawnThingOnRemoved != null)
            {
                ThoughtUtility.GiveThoughtsForPawnOrganHarvested(pawn, billDoer);
            }
        }
        else if (pawn.health?.hediffSet?.PartIsMissing(targetKidney) == true)
        {
            pawn.health.RestorePart(targetKidney);
        }

        if (pawn.health == null)
        {
            return;
        }

        Hediff tankHediff = pawn.health.AddHediff(recipe.addsHediff, part);
        if (tankHediff is Hediff_HumanTank dualTank)
        {
            dualTank.OccupiedKidneySide = TargetSide;
        }

        pawn.health.AddHediff(HumanTankerDefOf.HumanTanker_DualTankKidneyCavity, targetKidney);

        if (billDoer != null)
        {
            previousAddedPart?.Notify_SurgicallyReplaced(billDoer);
            if (ModsConfig.IdeologyActive)
            {
                Find.HistoryEventsManager.RecordEvent(new HistoryEvent(HistoryEventDefOf.InstalledProsthetic, billDoer.Named(HistoryEventArgsNames.Doer)));
            }
        }

        if (isViolation && billDoer != null)
        {
            ReportViolation(pawn, billDoer, pawn.HomeFaction, -70);
        }
    }
}

public sealed class Recipe_InstallDualTankLeft : Recipe_InstallDualTank
{
    protected override KidneySide TargetSide => KidneySide.Left;
}

public sealed class Recipe_InstallDualTankRight : Recipe_InstallDualTank
{
    protected override KidneySide TargetSide => KidneySide.Right;
}
