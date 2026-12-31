using System;
using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Integrations;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Jobs;

public sealed class JobDriver_DrawFromVat : JobDriver
{
    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed)
            && pawn.Reserve(TargetB, job, 1, -1, null, errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOn(() => !TargetB.Cell.IsValid || pawn.Map == null);
        this.FailOn(() => pawn.IsPrisonerOfColony && pawn.IsHashIntervalTick(30) && !PrisonExpandedBridge.AllowsTankWork(pawn));

        Toil gotoVat = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch)
            .FailOnDespawnedOrNull(TargetIndex.A)
            .FailOn(IsVatTargetInvalid)
            .FailOn(IsDestinationInvalidBeforeDraw);

        Toil waitDraw = ToilMaker.MakeToil("WaitDrawFromLivingVat");
        waitDraw.defaultCompleteMode = ToilCompleteMode.Delay;
        waitDraw.defaultDuration = BulkHaulPlanner.MinTransferTicks;
        waitDraw.FailOnDespawnedOrNull(TargetIndex.A);
        waitDraw.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        waitDraw.FailOn(IsVatTargetInvalid);
        waitDraw.FailOn(IsDestinationInvalidBeforeDraw);
        waitDraw.initAction = () =>
        {
            Pawn? vatPawn = TargetA.Thing as Pawn;
            Hediff_HumanTank? vatTank = TankUtility.TryGetTank(vatPawn);
            ThingDef? targetDef = job.thingDefToCarry;
            StorageSettings? destSettings = GetDestinationSettings(vatPawn, vatTank);
            if (vatPawn == null || vatTank == null || targetDef == null || destSettings == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int extractable = vatTank.CountExtractableForPriority(targetDef, destSettings.Priority, destSettings, allowRotten: vatPawn.Downed);
            if (extractable <= 0)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int takeCount = Math.Min(
                job.count > 0 ? job.count : targetDef.stackLimit,
                extractable);
            float liters = takeCount * TankMath.ComputeUnitLiters(targetDef.BaseMass);
            int duration = BulkHaulPlanner.ComputeTransferDurationTicks(liters, isPlumbingSourceOrDest: true);
            waitDraw.defaultDuration = duration;
            ticksLeftThisToil = duration;
        };
        waitDraw.WithProgressBarToilDelay(TargetIndex.A);

        Toil applyDraw = ToilMaker.MakeToil("ApplyDrawFromLivingVat");
        applyDraw.defaultCompleteMode = ToilCompleteMode.Instant;
        applyDraw.initAction = () =>
        {
            if (IsVatTargetInvalid())
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            Pawn? vatPawn = TargetA.Thing as Pawn;
            Hediff_HumanTank? vatTank = TankUtility.TryGetTank(vatPawn);
            ThingDef? targetDef = job.thingDefToCarry;
            if (vatPawn == null || vatPawn.Dead || !vatPawn.Spawned || vatTank == null || targetDef == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int availCarry = pawn.carryTracker.AvailableStackSpace(targetDef);
            if (availCarry <= 0)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            StorageSettings? destSettings = GetDestinationSettings(vatPawn, vatTank);
            if (destSettings == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int availableInVat = vatTank.CountExtractableForPriority(targetDef, destSettings.Priority, destSettings, allowRotten: vatPawn.Downed);
            int requested = job.count > 0 ? Math.Min(job.count, availCarry) : availCarry;
            int toExtract = Math.Min(requested, availableInVat);
            if (toExtract <= 0
                || !vatTank.TryExtractLiquidForDestinationPriority(targetDef, toExtract, destSettings.Priority, out Thing? extracted, destSettings, allowRotten: vatPawn.Downed)
                || extracted == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int extractedCount = extracted.stackCount;
            int taken = pawn.carryTracker.TryStartCarry(extracted, extractedCount);
            if (taken < extractedCount && !extracted.Destroyed && extracted.stackCount > 0 && extracted.holdingOwner == null)
            {
                vatTank.TryAddLiquid(extracted);
                if (!extracted.Destroyed && extracted.stackCount > 0 && extracted.holdingOwner == null && pawn.Map != null)
                {
                    GenPlace.TryPlaceThing(extracted, vatPawn.Position, pawn.Map, ThingPlaceMode.Near);
                }
            }

            if (taken <= 0 || pawn.carryTracker.CarriedThing == null)
            {
                EndJobWith(JobCondition.Incompletable);
            }
        };

        Toil gotoDest = Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.ClosestTouch)
            .FailOn(() => pawn.IsPrisonerOfColony && !PrisonExpandedBridge.IsCellAllowedForPrisoner(pawn, TargetB.Cell));
        Toil placeHauled = Toils_Haul.PlaceHauledThingInCell(TargetIndex.B, gotoDest, storageMode: true);

        yield return gotoVat;
        yield return waitDraw;
        yield return applyDraw;
        yield return gotoDest;
        yield return placeHauled;
    }

    private bool IsVatTargetInvalid()
    {
        if (TargetA.Thing is not Pawn vatPawn)
        {
            return true;
        }

        if (!job.playerForced && (vatPawn.IsForbidden(pawn) || (pawn.IsPrisonerOfColony && vatPawn.IsForbidden(Faction.OfPlayer))))
        {
            return true;
        }

        if (pawn.IsPrisonerOfColony && !PrisonExpandedBridge.IsCellAllowedForPrisoner(pawn, vatPawn.Position))
        {
            return true;
        }

        return !TankJobGuardRules.IsVatTargetUsable(
            isSpawned: vatPawn.Spawned,
            isDead: vatPawn.Dead,
            isDrafted: vatPawn.Drafted,
            isHostileToActor: vatPawn.HostileTo(pawn),
            isInAggroMentalState: vatPawn.InAggroMentalState,
            isPrisonBreaking: PrisonBreakUtility.IsPrisonBreaking(vatPawn),
            hasTank: TankUtility.TryGetTank(vatPawn) != null);
    }

    private bool IsDestinationInvalidBeforeDraw()
    {
        Map? map = pawn.Map;
        if (map == null || !TargetB.Cell.IsValid)
        {
            return true;
        }

        if (TargetB.Cell.IsForbidden(pawn)
            || TargetB.Cell.ContainsStaticFire(map)
            || (pawn.IsPrisonerOfColony && !PrisonExpandedBridge.IsCellAllowedForPrisoner(pawn, TargetB.Cell)))
        {
            return true;
        }

        ThingDef? targetDef = job.thingDefToCarry;
        if (targetDef == null)
        {
            return true;
        }

        Pawn? vatPawn = TargetA.Thing as Pawn;
        Hediff_HumanTank? vatTank = TankUtility.TryGetTank(vatPawn);
        StorageSettings? destSettings = GetDestinationSettings(vatPawn, vatTank);
        if (vatPawn == null || vatTank == null || destSettings == null || TargetB.Cell.GetItemStackSpaceLeftFor(map, targetDef) <= 0)
        {
            return true;
        }

        return vatTank.CountExtractableForPriority(targetDef, destSettings.Priority, destSettings, allowRotten: vatPawn.Downed) <= 0;
    }

    private StorageSettings? GetDestinationSettings(Pawn? vatPawn, Hediff_HumanTank? vatTank)
    {
        Map? map = pawn.Map;
        if (map == null || vatPawn == null || vatTank == null || !TargetB.Cell.IsValid)
        {
            return null;
        }

        SlotGroup? group = TargetB.Cell.GetSlotGroup(map);
        if (group == null || group.parent == null || !group.parent.HaulDestinationEnabled)
        {
            return null;
        }

        Faction expectedFaction = pawn.IsPrisonerOfColony ? Faction.OfPlayer : pawn.Faction;
        if (group.parent is Thing parentThing && parentThing.Faction != expectedFaction)
        {
            return null;
        }

        if (job.thingDefToCarry != null && !vatTank.HasStoredSampleAcceptedBy(job.thingDefToCarry, group.Settings, allowRotten: vatPawn.Downed))
        {
            return null;
        }

        return group.Settings;
    }
}
