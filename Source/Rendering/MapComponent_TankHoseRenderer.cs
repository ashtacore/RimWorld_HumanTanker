using System;
using System.Collections.Generic;
using System.Reflection;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Integrations;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace HumanTanker.Rendering;

/// <summary>
/// Purely visual zero-delay curved hose overlay rendered between a tanker pawn's torso
/// and active fill/dispense/refuel/milk/pipe targets. Adds 0 ticks to any job.
/// </summary>
public sealed class MapComponent_TankHoseRenderer : MapComponent
{
    private static readonly Dictionary<HoseColor, Material> MaterialCache = new();
    private static readonly Func<JobDriver, Toil?>? CurToilGetter = CreatePropertyGetter<JobDriver, Toil?>("CurToil");
    private static readonly Func<CompHasGatherableBodyResource, ThingDef?>? ResourceDefGetter =
        CreatePropertyGetter<CompHasGatherableBodyResource, ThingDef?>("ResourceDef");
    private static bool _defaultMilkDefResolved;
    private static ThingDef? _defaultMilkDef;
    private readonly List<PipeNetHandle> _pipeScratch = new(2);

    private static Func<TInstance, TResult>? CreatePropertyGetter<TInstance, TResult>(string propertyName)
    {
        try
        {
            MethodInfo? getter = typeof(TInstance)
                .GetProperty(propertyName, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                ?.GetGetMethod(nonPublic: true);
            return getter != null
                ? (Func<TInstance, TResult>)Delegate.CreateDelegate(typeof(Func<TInstance, TResult>), getter)
                : null;
        }
        catch (Exception ex)
        {
            Log.Warning($"[HumanTanker] Failed to bind {typeof(TInstance).Name}.{propertyName} getter: {ex.Message}");
            return null;
        }
    }

    public MapComponent_TankHoseRenderer(Map map) : base(map)
    {
    }

    public override void MapComponentUpdate()
    {
        if (Find.CurrentMap != map || !WorldRendererUtility.DrawingMap || !TankUtility.HasAnyTankOnMap(map))
        {
            return;
        }

        IReadOnlyList<Pawn> pawns = map.mapPawns.AllPawnsSpawned;
        for (int i = 0; i < pawns.Count; i++)
        {
            Pawn pawn = pawns[i];
            if (pawn == null || pawn.Dead || pawn.CurJob == null || pawn.CurJobDef == null)
            {
                continue;
            }

            string jobDefName = pawn.CurJobDef.defName;
            if (!HoseVisualModel.IsTankHoseJob(jobDefName))
            {
                continue;
            }

            bool isDrawFromVat = string.Equals(jobDefName, "HumanTanker_DrawFromVat", StringComparison.Ordinal);
            bool isFeedFromTanker = string.Equals(jobDefName, "HumanTanker_FeedFromTanker", StringComparison.Ordinal);
            bool isRefuelFromVat = string.Equals(jobDefName, "HumanTanker_RefuelFromVat", StringComparison.Ordinal);
            bool isMilkJob = string.Equals(jobDefName, "Milk", StringComparison.Ordinal)
                || string.Equals(jobDefName, "EqualMilking_Milk", StringComparison.Ordinal);

            Hediff_HumanTank? pawnTank = TankUtility.TryGetTank(pawn);
            bool hasTankOrVat = pawnTank != null || isDrawFromVat || isFeedFromTanker || isRefuelFromVat;

            JobDriver? curDriver = pawn.jobs?.curDriver;
            Toil? curToil = curDriver != null && CurToilGetter != null ? CurToilGetter(curDriver) : null;
            bool isActiveToil = IsActiveTransferToil(curToil, isMilkJob);
            bool isMoving = pawn.pather != null && pawn.pather.Moving;

            // For RefuelFromVat, draw hose to TargetB (vat pawn) during WaitDrawFuelFromVat and TargetA (building) during WaitRefuelFromVat
            LocalTargetInfo hoseTarget = isRefuelFromVat
                && curToil?.debugName != null
                && curToil.debugName.IndexOf("DrawFuel", StringComparison.Ordinal) >= 0
                ? pawn.CurJob.targetB
                : pawn.CurJob.targetA;

            if (!hoseTarget.IsValid)
            {
                continue;
            }

            // Exclude Equal Milking self/machine milking and non-capturing milk states
            ThingDef? milkDef = null;
            if (isMilkJob)
            {
                if (pawnTank == null || hoseTarget.Thing == pawn || pawn.CurJob.targetB.HasThing)
                {
                    continue;
                }

                milkDef = ResolveMilkDef(hoseTarget.Thing);
                if (milkDef == null || pawnTank.EstimateCanAddCount(milkDef, 1) <= 0)
                {
                    continue;
                }
            }

            Vector3 startPos = pawn.DrawPos;
            startPos.z -= 0.15f; // Approximate torso anchor
            Vector3 endPos = hoseTarget.HasThing && hoseTarget.Thing != null && hoseTarget.Thing.Spawned
                ? hoseTarget.Thing.DrawPos
                : hoseTarget.CenterVector3;

            float dx = endPos.x - startPos.x;
            float dz = endPos.z - startPos.z;
            float distSq = dx * dx + dz * dz;

            if (!HoseVisualModel.ShouldRenderHose(hasTankOrVat, jobDefName, isActiveToil, isMoving, distSq))
            {
                continue;
            }

            string? liquidDefName = ResolveActiveLiquidDefName(pawnTank, pawn.CurJob, hoseTarget, isDrawFromVat || isFeedFromTanker, isMilkJob, milkDef);
            HoseColor color = HoseVisualModel.GetLiquidColor(liquidDefName);
            DrawCurvedHose(startPos, endPos, color);
        }
    }

    private static bool IsActiveTransferToil(Toil? curToil, bool isMilkJob)
    {
        if (curToil == null)
        {
            return false;
        }

        if (isMilkJob)
        {
            // Vanilla JobDriver_GatherAnimalBodyResources & Equal Milking gather toil uses ToilCompleteMode.Never
            return curToil.defaultCompleteMode == ToilCompleteMode.Never;
        }

        string? name = curToil.debugName;
        return !string.IsNullOrEmpty(name)
            && (name.StartsWith("Wait", StringComparison.Ordinal) || name.StartsWith("Apply", StringComparison.Ordinal));
    }

    private static ThingDef? ResolveMilkDef(Thing? targetThing)
    {
        CompMilkable? milkable = targetThing?.TryGetComp<CompMilkable>();
        if (milkable != null)
        {
            ThingDef? resourceDef = ResourceDefGetter != null ? ResourceDefGetter(milkable) : null;
            if (resourceDef != null)
            {
                return resourceDef;
            }

            if (milkable.Props?.milkDef != null)
            {
                return milkable.Props.milkDef;
            }
        }

        if (!_defaultMilkDefResolved)
        {
            _defaultMilkDefResolved = true;
            _defaultMilkDef = DefDatabase<ThingDef>.GetNamedSilentFail("Milk");
        }

        return _defaultMilkDef;
    }

    private string? ResolveActiveLiquidDefName(
        Hediff_HumanTank? pawnTank,
        Job job,
        LocalTargetInfo targetA,
        bool isDrawFromVat,
        bool isMilkJob,
        ThingDef? milkDef)
    {
        if (job.thingDefToCarry != null)
        {
            return job.thingDefToCarry.defName;
        }

        if (isDrawFromVat && targetA.Thing is Pawn vatPawn)
        {
            Hediff_HumanTank? vatTank = TankUtility.TryGetTank(vatPawn);
            return vatTank?.ChamberALiquidDef?.defName ?? vatTank?.ChamberBLiquidDef?.defName;
        }

        if (isMilkJob)
        {
            return milkDef?.defName ?? "Milk";
        }

        if (targetA.HasThing && targetA.Thing != null)
        {
            // Check Item and CompRefuelable first (O(1), zero allocation) before PipeSystem fallback
            if (targetA.Thing.def.category == ThingCategory.Item)
            {
                return targetA.Thing.def.defName;
            }

            if (pawnTank != null)
            {
                CompRefuelable? refuelable = targetA.Thing.TryGetComp<CompRefuelable>();
                if (refuelable?.Props.fuelFilter != null)
                {
                    ThingDef? fuelDef = pawnTank.FindFirstMatchingFuelDef(refuelable.Props.fuelFilter);
                    if (fuelDef != null)
                    {
                        return fuelDef.defName;
                    }
                }
            }

            if (PipeSystemBridge.IsAvailable && PipeSystemBridge.TryGetPipeNets(targetA.Thing, _pipeScratch) && _pipeScratch.Count > 0)
            {
                return _pipeScratch[0].LiquidDef.defName;
            }
        }

        return pawnTank?.ChamberALiquidDef?.defName ?? pawnTank?.ChamberBLiquidDef?.defName;
    }

    private static void DrawCurvedHose(Vector3 startPos, Vector3 endPos, HoseColor color)
    {
        Material mat = GetOrCreateMaterial(color);
        float y = AltitudeLayer.MoteOverhead.AltitudeFor();
        Point2D p0 = new(startPos.x, startPos.z);
        Point2D p2 = new(endPos.x, endPos.z);
        Point2D p1 = HoseVisualModel.ComputeSagControlPoint(p0, p2);

        const int segments = HoseVisualModel.DefaultSegmentCount;
        Point2D prev = p0;
        for (int s = 1; s <= segments; s++)
        {
            float t = s / (float)segments;
            Point2D next = HoseVisualModel.EvaluateQuadraticBezier(p0, p1, p2, t);
            Vector3 a = new(prev.X, y, prev.Z);
            Vector3 b = new(next.X, y, next.Z);
            GenDraw.DrawLineBetween(a, b, mat, 0.14f);
            prev = next;
        }
    }

    private static Material GetOrCreateMaterial(HoseColor color)
    {
        if (!MaterialCache.TryGetValue(color, out Material? mat) || mat == null)
        {
            mat = SolidColorMaterials.SimpleSolidColorMaterial(new Color(color.R, color.G, color.B, color.A));
            MaterialCache[color] = mat;
        }

        return mat;
    }
}
