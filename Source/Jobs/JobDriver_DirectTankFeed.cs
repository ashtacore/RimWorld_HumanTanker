using System;
using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Integrations;
using HumanTanker.Mod;
using RimWorld;
using Verse;
using Verse.AI;

namespace HumanTanker.Jobs;

/// <summary>
/// Allows a hungry pawn to feed directly from a compatible non-drafted tanker pawn via pressurized hose
/// faster than normal ingestion. Supports up to 3 simultaneous feeders with a Multi-Feeder Manifold
/// (or 2 while the tanker works/uses their tank) without conflicting ReservationManager locks.
/// </summary>
public sealed class JobDriver_FeedFromTanker : JobDriver
{
    private const int DefaultBaseIngestTicks = 200;
    private bool _isEngaged;

    public override void ExposeData()
    {
        base.ExposeData();
        Scribe_Values.Look(ref _isEngaged, "ht_isEngaged", false);

        if (Scribe.mode == LoadSaveMode.PostLoadInit
            && pawn != null
            && TargetA.Thing is Pawn tanker)
        {
            TankUtility.TryGetTank(tanker)?.ReclaimFeederPortOnLoad(pawn.thingIDNumber, _isEngaged);
        }
    }

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        if (TargetA.Thing is not Pawn tanker || tanker == pawn)
        {
            return false;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(tanker);
        return tank != null && tank.TryClaimFeederPort(pawn);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        AddFinishAction(_ =>
        {
            _isEngaged = false;
            if (TargetA.Thing is Pawn tanker)
            {
                TankUtility.TryGetTank(tanker)?.ReleaseFeederPort(pawn.thingIDNumber);
            }
        });

        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(IsTankerUnavailableTick);

        Toil gotoTanker = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil waitFeed = ToilMaker.MakeToil("WaitFeedFromTanker");
        waitFeed.defaultCompleteMode = ToilCompleteMode.Delay;
        waitFeed.defaultDuration = DirectTankFeedRules.ComputeDirectFeedDurationTicks(DefaultBaseIngestTicks);
        waitFeed.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        waitFeed.AddFinishAction(() =>
        {
            _isEngaged = false;
            if (TargetA.Thing is Pawn tanker)
            {
                TankUtility.TryGetTank(tanker)?.UnmarkFeederEngaged(pawn.thingIDNumber);
            }
        });
        waitFeed.initAction = () =>
        {
            Pawn? tanker = TargetA.Thing as Pawn;
            Hediff_HumanTank? tank = TankUtility.TryGetTank(tanker);
            Need_Food? food = pawn.needs?.food;
            bool careTitle = !job.playerForced && food != null && food.CurCategory < HungerCategory.Starving;
            Thing? sample = tank?.FindEdibleNutritiousSampleFor(pawn, pawn, careTitle);
            if (tanker == null || tank == null || sample == null || !tank.TryClaimFeederPort(pawn))
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            _isEngaged = true;
            tank.MarkFeederEngaged(pawn.thingIDNumber);
            job.thingDefToCarry = sample.def;
            int vanillaTicks = sample.def.ingestible?.baseIngestTicks ?? DefaultBaseIngestTicks;
            int duration = DirectTankFeedRules.ComputeDirectFeedDurationTicks(vanillaTicks);
            waitFeed.defaultDuration = duration;
            ticksLeftThisToil = duration;
        };
        waitFeed.tickAction = () =>
        {
            if (TargetA.Thing is Pawn tanker)
            {
                pawn.rotationTracker.FaceTarget(tanker);
            }
        };
        waitFeed.WithProgressBarToilDelay(TargetIndex.A);

        Toil applyFeed = ToilMaker.MakeToil("ApplyFeedFromTanker");
        applyFeed.defaultCompleteMode = ToilCompleteMode.Instant;
        applyFeed.initAction = () =>
        {
            if (IsTankerUnavailableTick())
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            Pawn? tanker = TargetA.Thing as Pawn;
            Hediff_HumanTank? tank = TankUtility.TryGetTank(tanker);
            Need_Food? food = pawn.needs?.food;
            if (tanker == null || tank == null || food == null)
            {
                return;
            }

            if ((pawn.Position - tanker.Position).LengthHorizontalSquared > HoseVisualModel.DefaultMaxHoseReachSquared)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            float wanted = MathF.Max(0f, food.MaxLevel - food.CurLevel);
            if (wanted <= 0.01f)
            {
                return;
            }

            bool careTitle = !job.playerForced && food.CurCategory < HungerCategory.Starving;
            tank.TryConsumeDirectFeedFor(pawn, pawn, wanted, careTitle);
        };

        yield return gotoTanker;
        yield return waitFeed;
        yield return applyFeed;
    }

    private bool IsTankerUnavailableTick()
    {
        if (TargetA.Thing is not Pawn tanker || pawn.needs?.food == null)
        {
            return true;
        }

        if (!job.playerForced && (tanker.IsForbidden(pawn)
            || (pawn.IsPrisonerOfColony
                && (tanker.IsForbidden(Faction.OfPlayer) || !PrisonExpandedBridge.IsCellAllowedForPrisoner(pawn, tanker.Position)))))
        {
            return true;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(tanker);
        bool usable = DirectTankFeedRules.CanUseTankerForExternalDirectAccess(
            samePawn: tanker == pawn,
            tankerSpawned: tanker.Spawned,
            tankerDead: tanker.Dead,
            tankerDrafted: tanker.Drafted,
            tankerHostileToActor: tanker.HostileTo(pawn),
            tankerInAggroMentalState: tanker.InAggroMentalState,
            tankerPrisonBreaking: PrisonBreakUtility.IsPrisonBreaking(tanker),
            tankerActivelyMoving: false, // Moving tankers fail via FailOnCannotTouch during waitFeed
            hasTank: tank != null);
        if (!usable || tank == null)
        {
            return true;
        }

        if (!tank.CanAcceptExternalFeeder(pawn))
        {
            return true;
        }

        // O(1)/lightweight per-tick fluid presence check; full GetStatValue/WillEat runs at job creation, waitFeed.initAction, and applyFeed.
        return job.thingDefToCarry != null
            ? tank.CountStored(job.thingDefToCarry) <= 0
            : tank.StoredLiters <= 0f;
    }

    internal static bool IsEmergencyJob(JobDef? jobDef)
    {
        if (jobDef == null)
        {
            return false;
        }

        return jobDef == JobDefOf.BeatFire
            || jobDef == JobDefOf.ExtinguishSelf
            || jobDef == JobDefOf.Flee
            || jobDef == JobDefOf.FleeAndCower
            || jobDef == JobDefOf.TendPatient
            || jobDef == JobDefOf.Rescue
            || jobDef == JobDefOf.AttackMelee
            || jobDef == JobDefOf.AttackStatic;
    }
}

/// <summary>
/// Allows a tanker pawn (doctor/warden) to directly feed a hungry patient, prisoner, or downed animal
/// from their own tank via pressurized hose without fetching meals from storage.
/// </summary>
public sealed class JobDriver_FeedOtherFromTank : JobDriver
{
    private const int DefaultBaseIngestTicks = 200;

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedOrNull(TargetIndex.A);
        this.FailOn(() => IsFeedTargetInvalid(checkEdibleSample: false));

        Toil gotoTarget = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil waitFeed = ToilMaker.MakeToil("WaitFeedOtherFromTank");
        waitFeed.defaultCompleteMode = ToilCompleteMode.Delay;
        waitFeed.defaultDuration = DirectTankFeedRules.ComputeDirectFeedDurationTicks(DefaultBaseIngestTicks);
        waitFeed.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        waitFeed.initAction = () =>
        {
            Pawn? patient = TargetA.Thing as Pawn;
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            bool careTitle = !job.playerForced && patient?.needs?.food != null && patient.needs.food.CurCategory < HungerCategory.Starving;
            Thing? sample = patient != null ? tank?.FindEdibleNutritiousSampleFor(patient, pawn, careTitle) : null;
            if (patient == null || tank == null || sample == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            job.thingDefToCarry = sample.def;
            int vanillaTicks = sample.def.ingestible?.baseIngestTicks ?? DefaultBaseIngestTicks;
            int duration = DirectTankFeedRules.ComputeDirectFeedDurationTicks(vanillaTicks);
            waitFeed.defaultDuration = duration;
            ticksLeftThisToil = duration;
        };
        waitFeed.WithProgressBarToilDelay(TargetIndex.A);

        Toil applyFeed = ToilMaker.MakeToil("ApplyFeedOtherFromTank");
        applyFeed.defaultCompleteMode = ToilCompleteMode.Instant;
        applyFeed.initAction = () =>
        {
            if (IsFeedTargetInvalid(checkEdibleSample: true))
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            Pawn? patient = TargetA.Thing as Pawn;
            Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
            Need_Food? food = patient?.needs?.food;
            if (patient == null || tank == null || food == null)
            {
                return;
            }

            float wanted = MathF.Max(0f, food.MaxLevel - food.CurLevel);
            if (wanted <= 0.01f)
            {
                return;
            }

            bool careTitle = !job.playerForced && food.CurCategory < HungerCategory.Starving;
            tank.TryConsumeDirectFeedFor(patient, pawn, wanted, careTitle);
        };

        yield return gotoTarget;
        yield return waitFeed;
        yield return applyFeed;
    }

    private bool IsFeedTargetInvalid(bool checkEdibleSample)
    {
        if (TargetA.Thing is not Pawn target)
        {
            return true;
        }

        if (!job.playerForced && target.IsForbidden(pawn))
        {
            return true;
        }

        if (target.InAggroMentalState || PrisonBreakUtility.IsPrisonBreaking(target))
        {
            return true;
        }

        if (!FeedPatientUtility.ShouldBeFed(target) && !WardenFeedUtility.ShouldBeFed(target))
        {
            return true;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        Need_Food? food = target.needs?.food;
        bool needsFood = food != null && (job.playerForced ? food.CurLevelPercentage < 0.99f : food.CurLevelPercentage < 0.95f);

        bool hasFood;
        if (tank == null)
        {
            hasFood = false;
        }
        else if (checkEdibleSample)
        {
            bool careTitle = !job.playerForced && food != null && food.CurCategory < HungerCategory.Starving;
            hasFood = tank.FindEdibleNutritiousSampleFor(target, pawn, careTitle) != null;
        }
        else
        {
            hasFood = job.thingDefToCarry != null
                ? tank.CountStored(job.thingDefToCarry) > 0
                : tank.StoredLiters > 0f;
        }

        return !DirectTankFeedRules.CanDirectFeedTargetFromTank(
            samePawn: target == pawn,
            actorHasTank: tank != null,
            targetSpawned: target.Spawned,
            targetDead: target.Dead,
            targetDrafted: target.Drafted,
            targetHostileToActor: target.HostileTo(pawn),
            targetNeedsFood: needsFood,
            tankHasEdibleFoodForTarget: hasFood);
    }
}

/// <summary>
/// Allows a colonist to draw liquid fuel directly from a nearby non-drafted living storage vat / tanker pawn
/// (TargetB) and refuel a fuel-consuming building (TargetA).
/// </summary>
public sealed class JobDriver_RefuelFromVat : JobDriver
{
    private const int VanillaRefuelTicks = 240;

    public override bool TryMakePreToilReservations(bool errorOnFailed)
    {
        return pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed)
            && pawn.Reserve(TargetB, job, 1, -1, null, errorOnFailed);
    }

    protected override IEnumerable<Toil> MakeNewToils()
    {
        this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
        this.FailOn(IsRefuelBuildingInvalid);

        Toil gotoVat = Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch)
            .FailOnDespawnedOrNull(TargetIndex.B)
            .FailOn(IsVatFuelSourceInvalid);

        Toil waitDraw = ToilMaker.MakeToil("WaitDrawFuelFromVat");
        waitDraw.defaultCompleteMode = ToilCompleteMode.Delay;
        waitDraw.defaultDuration = BulkHaulPlanner.MinTransferTicks;
        waitDraw.FailOnDespawnedOrNull(TargetIndex.B);
        waitDraw.FailOnCannotTouch(TargetIndex.B, PathEndMode.Touch);
        waitDraw.FailOn(IsVatFuelSourceInvalid);
        waitDraw.initAction = () =>
        {
            Pawn? vatPawn = TargetB.Thing as Pawn;
            Hediff_HumanTank? vatTank = TankUtility.TryGetTank(vatPawn);
            CompRefuelable? comp = TargetA.Thing?.TryGetComp<CompRefuelable>();
            ThingDef? fuelDef = vatTank?.FindFirstMatchingFuelDef(comp?.Props.fuelFilter);
            if (vatPawn == null || vatTank == null || comp == null || fuelDef == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int needed = comp.GetFuelCountToFullyRefuel();
            int available = vatTank.CountStored(fuelDef);
            int carryCap = pawn.carryTracker.AvailableStackSpace(fuelDef);
            int toDraw = Math.Min(Math.Min(needed, available), carryCap);
            if (toDraw <= 0 || (comp.Props.atomicFueling && toDraw < needed))
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            job.thingDefToCarry = fuelDef;
            job.count = toDraw;
            float liters = toDraw * TankMath.ComputeUnitLiters(fuelDef.BaseMass);
            int duration = BulkHaulPlanner.ComputeTransferDurationTicks(liters, isPlumbingSourceOrDest: true);
            waitDraw.defaultDuration = duration;
            ticksLeftThisToil = duration;
        };
        waitDraw.WithProgressBarToilDelay(TargetIndex.B);

        Toil applyDraw = ToilMaker.MakeToil("ApplyDrawFuelFromVat");
        applyDraw.defaultCompleteMode = ToilCompleteMode.Instant;
        applyDraw.initAction = () =>
        {
            if (IsVatFuelSourceInvalid() || IsRefuelBuildingInvalid())
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            Pawn? vatPawn = TargetB.Thing as Pawn;
            Hediff_HumanTank? vatTank = TankUtility.TryGetTank(vatPawn);
            CompRefuelable? comp = TargetA.Thing?.TryGetComp<CompRefuelable>();
            ThingDef? fuelDef = job.thingDefToCarry ?? vatTank?.FindFirstMatchingFuelDef(comp?.Props.fuelFilter);
            if (vatPawn == null || vatTank == null || comp == null || fuelDef == null)
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int needed = comp.GetFuelCountToFullyRefuel();
            int carryCap = pawn.carryTracker.AvailableStackSpace(fuelDef);
            int toExtract = Math.Min(Math.Min(needed, vatTank.CountStored(fuelDef)), carryCap);
            if (toExtract <= 0 || (comp.Props.atomicFueling && toExtract < needed))
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            int remaining = toExtract;
            int totalTaken = 0;
            while (remaining > 0)
            {
                if (!vatTank.TryExtractLiquid(fuelDef, remaining, out Thing? extracted) || extracted == null)
                {
                    break;
                }

                int extractedCount = extracted.stackCount;
                int taken = pawn.carryTracker.TryStartCarry(extracted, extractedCount);
                totalTaken += taken;
                remaining -= taken;

                if (taken < extractedCount && !extracted.Destroyed && extracted.stackCount > 0 && extracted.holdingOwner == null)
                {
                    vatTank.TryAddLiquid(extracted);
                    if (!extracted.Destroyed && !extracted.Spawned && extracted.stackCount > 0 && extracted.holdingOwner == null && pawn.Map != null)
                    {
                        GenPlace.TryPlaceThing(extracted, vatPawn.Position, pawn.Map, ThingPlaceMode.Near);
                    }

                    break;
                }
            }

            Thing? carried = pawn.carryTracker.CarriedThing;
            if (totalTaken <= 0 || carried == null || (comp.Props.atomicFueling && carried.stackCount < needed))
            {
                if (totalTaken > 0 && carried != null && carried.def == fuelDef && !carried.Destroyed && carried.stackCount > 0)
                {
                    pawn.carryTracker.innerContainer.Remove(carried);
                    vatTank.TryAddLiquid(carried);
                    if (!carried.Destroyed && !carried.Spawned && carried.stackCount > 0 && carried.holdingOwner == null && pawn.Map != null)
                    {
                        GenPlace.TryPlaceThing(carried, vatPawn.Position, pawn.Map, ThingPlaceMode.Near);
                    }
                }

                EndJobWith(JobCondition.Incompletable);
            }
        };

        Toil gotoBuilding = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);

        Toil waitRefuel = ToilMaker.MakeToil("WaitRefuelFromVat");
        waitRefuel.defaultCompleteMode = ToilCompleteMode.Delay;
        waitRefuel.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
        int refuelTicks = BulkHaulPlanner.ComputeRefuelDurationTicks(VanillaRefuelTicks, HumanTankerMod.Settings.RefuelSpeedMultiplier);
        waitRefuel.defaultDuration = refuelTicks;
        waitRefuel.initAction = () => { ticksLeftThisToil = refuelTicks; };
        waitRefuel.WithProgressBarToilDelay(TargetIndex.A);

        Toil applyRefuel = ToilMaker.MakeToil("ApplyRefuelFromVat");
        applyRefuel.defaultCompleteMode = ToilCompleteMode.Instant;
        applyRefuel.initAction = () =>
        {
            if (IsRefuelBuildingInvalid())
            {
                EndJobWith(JobCondition.Incompletable);
                return;
            }

            CompRefuelable? comp = TargetA.Thing?.TryGetComp<CompRefuelable>();
            Thing? carried = pawn.carryTracker.CarriedThing;
            if (comp == null || carried == null || carried.Destroyed || carried.stackCount <= 0)
            {
                return;
            }

            if (comp.Props.fuelFilter == null || !comp.Props.fuelFilter.Allows(carried.def))
            {
                return;
            }

            int needed = comp.GetFuelCountToFullyRefuel();
            if (needed <= 0 || (comp.Props.atomicFueling && carried.stackCount < needed))
            {
                return;
            }

            int used = Math.Min(needed, carried.stackCount);
            if (used >= carried.stackCount)
            {
                pawn.carryTracker.DestroyCarriedThing();
            }
            else
            {
                carried.SplitOff(used).Destroy();
            }

            comp.Refuel(used);
        };

        yield return gotoVat;
        yield return waitDraw;
        yield return applyDraw;
        yield return gotoBuilding;
        yield return waitRefuel;
        yield return applyRefuel;
    }

    private bool IsRefuelBuildingInvalid()
    {
        Thing? target = TargetA.Thing;
        CompRefuelable? comp = target?.TryGetComp<CompRefuelable>();
        if (target == null || !target.Spawned || target.Destroyed || comp == null)
        {
            return true;
        }

        bool forbidden = target.IsForbidden(pawn) || (pawn.IsPrisonerOfColony && target.IsForbidden(Faction.OfPlayer));
        Faction expectedFaction = pawn.IsPrisonerOfColony ? Faction.OfPlayer : pawn.Faction;
        bool hostile = pawn.IsPrisonerOfColony ? target.HostileTo(Faction.OfPlayer) : target.HostileTo(pawn);
        bool autoRefuelAllowed = job.playerForced || (comp.allowAutoRefuel && comp.ShouldAutoRefuelNowIgnoringFuelPct);
        bool allowedWhenNotEmpty = comp.Props.allowRefuelIfNotEmpty || comp.FuelPercentOfMax <= 0f;

        return forbidden
            || target.IsBurning()
            || hostile
            || target.Faction != expectedFaction
            || comp.IsFull
            || !autoRefuelAllowed
            || !allowedWhenNotEmpty;
    }

    private bool IsVatFuelSourceInvalid()
    {
        if (TargetB.Thing is not Pawn vatPawn)
        {
            return true;
        }

        if (!job.playerForced && vatPawn.IsForbidden(pawn))
        {
            return true;
        }

        Hediff_HumanTank? vatTank = TankUtility.TryGetTank(vatPawn);
        bool usable = DirectTankFeedRules.CanUseTankerForExternalDirectAccess(
            samePawn: vatPawn == pawn,
            tankerSpawned: vatPawn.Spawned,
            tankerDead: vatPawn.Dead,
            tankerDrafted: vatPawn.Drafted,
            tankerHostileToActor: vatPawn.HostileTo(pawn),
            tankerInAggroMentalState: vatPawn.InAggroMentalState,
            tankerPrisonBreaking: PrisonBreakUtility.IsPrisonBreaking(vatPawn),
            tankerActivelyMoving: false,
            hasTank: vatTank != null);
        if (!usable || vatTank == null)
        {
            return true;
        }

        CompRefuelable? comp = TargetA.Thing?.TryGetComp<CompRefuelable>();
        if (comp?.Props.fuelFilter == null)
        {
            return true;
        }

        ThingDef? fuelDef = vatTank.FindFirstMatchingFuelDef(comp.Props.fuelFilter);
        if (fuelDef == null)
        {
            return true;
        }

        int stored = vatTank.CountStored(fuelDef);
        int needed = comp.GetFuelCountToFullyRefuel();
        return stored <= 0 || (comp.Props.atomicFueling && stored < needed);
    }
}
