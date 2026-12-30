using HumanTanker.Core;
using HumanTanker.Mod;
using RimWorld;
using Verse;

namespace HumanTanker.Implants;

public sealed class StatPart_TankMoveSpeed : StatPart
{
    public override void TransformValue(StatRequest req, ref float val)
    {
        if (req.Thing is not Pawn pawn)
        {
            return;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null)
        {
            return;
        }

        val *= TankMath.ComputeMoveSpeedFactor(HumanTankerMod.Settings, tank.FillFraction);
    }

    public override string? ExplanationPart(StatRequest req)
    {
        if (req.Thing is not Pawn pawn)
        {
            return null;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null)
        {
            return null;
        }

        float factor = TankMath.ComputeMoveSpeedFactor(HumanTankerMod.Settings, tank.FillFraction);
        return $"Human tank fill ({tank.FillFraction * 100f:F0}%): x{factor:F2}";
    }
}

public sealed class StatPart_TankCarryCapacity : StatPart
{
    public override void TransformValue(StatRequest req, ref float val)
    {
        if (req.Thing is not Pawn pawn)
        {
            return;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null)
        {
            return;
        }

        val *= TankMath.ComputeCarryCapacityFactor(HumanTankerMod.Settings, tank.FillFraction);
    }

    public override string? ExplanationPart(StatRequest req)
    {
        if (req.Thing is not Pawn pawn)
        {
            return null;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null)
        {
            return null;
        }

        float factor = TankMath.ComputeCarryCapacityFactor(HumanTankerMod.Settings, tank.FillFraction);
        if (factor >= 0.999f)
        {
            return null;
        }

        return $"Human tank fill ({tank.FillFraction * 100f:F0}%): x{factor:F2}";
    }
}

public sealed class StatPart_TankRefrigeratedComfyTemp : StatPart
{
    public override void TransformValue(StatRequest req, ref float val)
    {
        if (req.Thing is not Pawn pawn)
        {
            return;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null || !tank.HasRefrigeration)
        {
            return;
        }

        val += TankAttachmentLogic.ComputeRefrigeratedComfyTempShift(HumanTankerMod.Settings, true);
    }

    public override string? ExplanationPart(StatRequest req)
    {
        if (req.Thing is not Pawn pawn)
        {
            return null;
        }

        Hediff_HumanTank? tank = TankUtility.TryGetTank(pawn);
        if (tank == null || !tank.HasRefrigeration)
        {
            return null;
        }

        float shift = TankAttachmentLogic.ComputeRefrigeratedComfyTempShift(HumanTankerMod.Settings, true);
        if (shift <= 0f)
        {
            return null;
        }

        return $"Refrigerated liquid tank: {shift.ToStringByStyle(ToStringStyle.TemperatureOffset, ToStringNumberSense.Offset)}";
    }
}
