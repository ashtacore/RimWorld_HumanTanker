using System;
using System.Collections.Generic;
using HumanTanker.Core;
using Verse;

namespace HumanTanker.Implants;

public static class TankUtility
{
    [ThreadStatic]
    private static int _autoFeedDepth;

    // Game-scoped O(1) index of living/existing Hediff_HumanTank instances keyed by pawn.thingIDNumber.
    // Eliminates O(N) hediffSet.hediffs scans across StatParts, ThoughtWorker, WorkGivers, and render loops.
    private static readonly Dictionary<int, Hediff_HumanTank> TanksByPawnId = new();
    private static readonly List<int> StaleIdScratch = new(8);
    private static Game? _registryGame;

    public static bool IsAutoFeedContext => _autoFeedDepth > 0;

    public static IDisposable EnterAutoFeedScope() => new AutoFeedScope();

    private static void EnsureRegistryGame()
    {
        Game? current = Current.Game;
        if (!ReferenceEquals(_registryGame, current))
        {
            TanksByPawnId.Clear();
            _registryGame = current;
        }
    }

    internal static void RegisterTank(Hediff_HumanTank? tank)
    {
        Pawn? pawn = tank?.pawn;
        if (tank == null || tank.IsRemoved || pawn == null || pawn.Destroyed || pawn.thingIDNumber < 0)
        {
            return;
        }

        EnsureRegistryGame();
        TanksByPawnId[pawn.thingIDNumber] = tank;
    }

    internal static void UnregisterTank(Hediff_HumanTank? tank)
    {
        Pawn? pawn = tank?.pawn;
        if (tank == null || pawn == null || pawn.thingIDNumber < 0)
        {
            return;
        }

        EnsureRegistryGame();
        if (TanksByPawnId.TryGetValue(pawn.thingIDNumber, out Hediff_HumanTank? current)
            && ReferenceEquals(current, tank))
        {
            TanksByPawnId.Remove(pawn.thingIDNumber);
        }
    }

    public static bool HasAnyTanks
    {
        get
        {
            EnsureRegistryGame();
            return TanksByPawnId.Count > 0;
        }
    }

    public static Hediff_HumanTank? TryGetTank(Pawn? pawn)
    {
        if (pawn?.health?.hediffSet == null)
        {
            return null;
        }

        int id = pawn.thingIDNumber;
        if (id >= 0)
        {
            EnsureRegistryGame();
            if (TanksByPawnId.TryGetValue(id, out Hediff_HumanTank? cached))
            {
                if (IsTankStillAttached(pawn, cached))
                {
                    return cached;
                }

                TanksByPawnId.Remove(id);
            }

            // During save loading (LoadingVars / ResolvingCrossRefs / PostLoadInit), another IExposable
            // (such as JobDriver_FeedFromTanker) may query a tanker before that tanker's Hediff_HumanTank
            // finishes PostLoadInit. Fall back to scanning hediffs only while Scribe is loading (zero cost during play).
            if (Scribe.mode == LoadSaveMode.Inactive)
            {
                return null;
            }
        }

        List<Hediff> hediffs = pawn.health.hediffSet.hediffs;
        for (int i = 0; i < hediffs.Count; i++)
        {
            if (hediffs[i] is Hediff_HumanTank tank && !tank.IsRemoved)
            {
                if (id >= 0 && tank.Part != null && !pawn.Destroyed)
                {
                    TanksByPawnId[id] = tank;
                }

                return tank;
            }
        }

        return null;
    }

    private static bool IsTankStillAttached(Pawn pawn, Hediff_HumanTank tank)
    {
        if (tank.IsRemoved || !ReferenceEquals(tank.pawn, pawn) || pawn.Destroyed)
        {
            return false;
        }

        List<Hediff>? hediffs = pawn.health?.hediffSet?.hediffs;
        return hediffs != null && hediffs.Contains(tank);
    }

    public static bool HasTank(Pawn? pawn) => TryGetTank(pawn) != null;

    /// <summary>
    /// Fast check whether at least one living spawned tanker pawn exists on the specified map.
    /// Lazily prunes destroyed/removed entries without allocating.
    /// </summary>
    public static bool HasAnyTankOnMap(Map? map)
    {
        if (map == null)
        {
            return false;
        }

        EnsureRegistryGame();
        if (TanksByPawnId.Count == 0)
        {
            return false;
        }

        StaleIdScratch.Clear();
        bool found = false;
        foreach (KeyValuePair<int, Hediff_HumanTank> kvp in TanksByPawnId)
        {
            Hediff_HumanTank tank = kvp.Value;
            Pawn? p = tank.pawn;
            if (p == null || !IsTankStillAttached(p, tank))
            {
                StaleIdScratch.Add(kvp.Key);
                continue;
            }

            if (!p.Dead && p.Spawned && p.Map == map)
            {
                found = true;
                break;
            }
        }

        PruneStaleScratch();
        return found;
    }

    /// <summary>
    /// Populates <paramref name="results"/> with all living spawned tanker pawns on <paramref name="map"/>.
    /// Caller owns <paramref name="results"/> to avoid cross-call aliasing and heap churn.
    /// </summary>
    public static void FillMapTankers(Map? map, List<Pawn> results)
    {
        results.Clear();
        if (map == null)
        {
            return;
        }

        EnsureRegistryGame();
        if (TanksByPawnId.Count == 0)
        {
            return;
        }

        StaleIdScratch.Clear();
        foreach (KeyValuePair<int, Hediff_HumanTank> kvp in TanksByPawnId)
        {
            Hediff_HumanTank tank = kvp.Value;
            Pawn? p = tank.pawn;
            if (p == null || !IsTankStillAttached(p, tank))
            {
                StaleIdScratch.Add(kvp.Key);
                continue;
            }

            if (!p.Dead && p.Spawned && p.Map == map)
            {
                results.Add(p);
            }
        }

        PruneStaleScratch();
    }

    private static void PruneStaleScratch()
    {
        if (StaleIdScratch.Count == 0)
        {
            return;
        }

        for (int i = 0; i < StaleIdScratch.Count; i++)
        {
            TanksByPawnId.Remove(StaleIdScratch[i]);
        }

        StaleIdScratch.Clear();
    }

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
