using System;
using System.Collections.Generic;
using HumanTanker.Core;
using HumanTanker.Implants;
using HumanTanker.Integrations;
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

    public MapComponent_TankHoseRenderer(Map map) : base(map)
    {
    }

    public override void MapComponentUpdate()
    {
        if (Find.CurrentMap != map || !WorldRendererUtility.DrawingMap)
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
            Hediff_HumanTank? pawnTank = TankUtility.TryGetTank(pawn);
            bool hasTankOrVat = pawnTank != null || isDrawFromVat;

            LocalTargetInfo targetA = pawn.CurJob.targetA;
            if (!targetA.IsValid)
            {
                continue;
            }

            bool isMoving = pawn.pather != null && pawn.pather.MovingNow;
            Vector3 startPos = pawn.DrawPos;
            startPos.z -= 0.15f; // Approximate torso anchor
            Vector3 endPos = targetA.HasThing && targetA.Thing != null && targetA.Thing.Spawned
                ? targetA.Thing.DrawPos
                : targetA.CenterVector3;

            float dx = endPos.x - startPos.x;
            float dz = endPos.z - startPos.z;
            float distSq = dx * dx + dz * dz;

            if (!HoseVisualModel.ShouldRenderHose(hasTankOrVat, jobDefName, isMoving, distSq))
            {
                continue;
            }

            string? liquidDefName = ResolveActiveLiquidDefName(pawn, pawnTank, pawn.CurJob, targetA, isDrawFromVat);
            HoseColor color = HoseVisualModel.GetLiquidColor(liquidDefName);
            DrawCurvedHose(startPos, endPos, color);
        }
    }

    private static string? ResolveActiveLiquidDefName(
        Pawn pawn,
        Hediff_HumanTank? pawnTank,
        Job job,
        LocalTargetInfo targetA,
        bool isDrawFromVat)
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

        if (targetA.HasThing && targetA.Thing != null)
        {
            if (PipeSystemBridge.TryGetPipeNet(targetA.Thing, out PipeNetHandle handle) && handle.IsValid)
            {
                return handle.LiquidDef.defName;
            }

            if (targetA.Thing.def.category == ThingCategory.Item)
            {
                return targetA.Thing.def.defName;
            }
        }

        if (string.Equals(job.def.defName, "Milk", StringComparison.Ordinal)
            || string.Equals(job.def.defName, "EqualMilking_Milk", StringComparison.Ordinal))
        {
            return "Milk";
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
