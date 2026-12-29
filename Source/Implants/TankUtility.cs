using System;
using System.Collections.Generic;
using HumanTanker.Core;
using Verse;

namespace HumanTanker.Implants;

public static class TankUtility
{
    [ThreadStatic]
    private static int _autoFeedDepth;

    public static bool IsAutoFeedContext => _autoFeedDepth > 0;

    public static IDisposable EnterAutoFeedScope() => new AutoFeedScope();

    public static Hediff_HumanTank? TryGetTank(Pawn? pawn)
    {
        if (pawn?.health?.hediffSet == null)
        {
            return null;
        }

        List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
        for (int i = 0; i < hediffs.Count; i++)
        {
            if (hediffs[i] is Hediff_HumanTank tank)
            {
                return tank;
            }
        }

        return null;
    }

    public static bool HasTank(Pawn? pawn) => TryGetTank(pawn) != null;

    public static BodyPartRecord? GetKidneyRecord(Pawn pawn, KidneySide side)
    {
        List<BodyPartRecord> parts = pawn.RaceProps.body.AllParts;
        string expectedToken = side == KidneySide.Left ? "left" : "right";
        BodyPartRecord? fallbackFirst = null;
        BodyPartRecord? fallbackSecond = null;

        for (int i = 0; i < parts.Count; i++)
        {
            BodyPartRecord part = parts[i];
            if (part.def != HumanTankerDefOf.Kidney)
            {
                continue;
            }

            if (fallbackFirst == null)
            {
                fallbackFirst = part;
            }
            else if (fallbackSecond == null)
            {
                fallbackSecond = part;
            }

            string label = (part.untranslatedCustomLabel ?? part.customLabel ?? part.Label ?? string.Empty).ToLowerInvariant();
            if (label.Contains(expectedToken))
            {
                return part;
            }
        }

        return side == KidneySide.Left ? fallbackFirst : fallbackSecond;
    }

    public static bool IsKidneyIntact(Pawn pawn, BodyPartRecord? kidney)
    {
        if (kidney == null || pawn.health?.hediffSet == null)
        {
            return false;
        }

        return !pawn.health.hediffSet.PartIsMissing(kidney)
            && !pawn.health.hediffSet.HasHediff(HumanTankerDefOf.HumanTanker_DualTankKidneyCavity, kidney);
    }

    private sealed class AutoFeedScope : IDisposable
    {
        private bool _disposed;

        public AutoFeedScope()
        {
            _autoFeedDepth++;
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                _autoFeedDepth--;
            }
        }
    }
}
