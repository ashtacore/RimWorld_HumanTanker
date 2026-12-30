using System.Collections.Generic;
using HumanTanker.Core;
using RimWorld;
using Verse;

namespace HumanTanker.Implants;

public abstract class Recipe_InstallTankAttachment : Recipe_Surgery
{
    protected abstract TankAttachmentKind AttachmentKind { get; }

    public override IEnumerable<BodyPartRecord> GetPartsToApplyOn(Pawn pawn, RecipeDef recipe)
    {
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank?.Part == null || !TankAttachmentLogic.CanInstallAttachment(true, tank.HasAttachment(AttachmentKind)))
        {
            yield break;
        }

        yield return tank.Part;
    }

    public override void ApplyOnPawn(
        Pawn pawn,
        BodyPartRecord part,
        Pawn billDoer,
        List<Thing> ingredients,
        Bill bill)
    {
        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null || !TankAttachmentLogic.CanInstallAttachment(true, tank.HasAttachment(AttachmentKind)))
        {
            return;
        }

        if (billDoer != null && CheckSurgeryFail(billDoer, pawn, ingredients, part, bill))
        {
            return;
        }

        if (billDoer != null)
        {
            TaleRecorder.RecordTale(TaleDefOf.DidSurgery, billDoer, pawn);
        }

        tank.SetAttachment(AttachmentKind, true);

        if (billDoer != null && ModsConfig.IdeologyActive)
        {
            Find.HistoryEventsManager.RecordEvent(new HistoryEvent(HistoryEventDefOf.InstalledProsthetic, billDoer.Named(HistoryEventArgsNames.Doer)));
        }

        if (billDoer != null && !PawnGenerator.IsBeingGenerated(pawn) && IsViolationOnPawn(pawn, part, billDoer.Faction))
        {
            ReportViolation(pawn, billDoer, pawn.HomeFaction, -70);
        }
    }
}

public sealed class Recipe_InstallAutoFeed : Recipe_InstallTankAttachment
{
    protected override TankAttachmentKind AttachmentKind => TankAttachmentKind.AutoFeed;
}

public sealed class Recipe_InstallRefrigeration : Recipe_InstallTankAttachment
{
    protected override TankAttachmentKind AttachmentKind => TankAttachmentKind.Refrigeration;
}

public sealed class Recipe_InstallCompressionValve : Recipe_InstallTankAttachment
{
    protected override TankAttachmentKind AttachmentKind => TankAttachmentKind.CompressionValve;
}

public sealed class Recipe_InstallFermentation : Recipe_InstallTankAttachment
{
    protected override TankAttachmentKind AttachmentKind => TankAttachmentKind.Fermentation;
}

public sealed class Recipe_InstallMultiFeeder : Recipe_InstallTankAttachment
{
    protected override TankAttachmentKind AttachmentKind => TankAttachmentKind.MultiFeeder;
}
