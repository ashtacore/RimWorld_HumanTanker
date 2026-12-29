using System.Collections.Generic;

namespace HumanTanker.Core;

public static class TankerWorkPriorityRules
{
    public const float DefaultMaxDeferralRadiusTiles = 45f;
    public const float DefaultMaxDeferralRadiusSquared = DefaultMaxDeferralRadiusTiles * DefaultMaxDeferralRadiusTiles;
    public const int DefaultDeferralWindowTicks = 120;
    public const int DefaultStarvationGraceTicks = 300;

    /// <summary>
    /// In RimWorld Pawn_WorkSettings, 0 = disabled, 1 = highest priority, 4 = lowest priority.
    /// Returns true when the tanker has equal or higher player-configured priority than the candidate.
    /// </summary>
    public static bool TankerHasEqualOrHigherPriority(int candidateWorkPriority, int tankerWorkPriority)
    {
        if (tankerWorkPriority <= 0)
        {
            return false;
        }

        return candidateWorkPriority <= 0 || tankerWorkPriority <= candidateWorkPriority;
    }

    public static bool ShouldDeferToMatchedTanker(
        bool forced,
        bool candidateIsMatchedTanker,
        int candidateWorkPriority,
        bool hasIdleReachableMatchedTanker,
        int bestTankerWorkPriority,
        float bestTankerDistanceSquared,
        float maxDeferralRadiusSquared,
        bool inStarvationGraceWindow)
    {
        if (forced || candidateIsMatchedTanker || !hasIdleReachableMatchedTanker || inStarvationGraceWindow)
        {
            return false;
        }

        if (!TankerHasEqualOrHigherPriority(candidateWorkPriority, bestTankerWorkPriority))
        {
            return false;
        }

        return bestTankerDistanceSquared >= 0f && bestTankerDistanceSquared <= maxDeferralRadiusSquared;
    }
}

/// <summary>
/// Tracks per-(map, target) deferral timestamps so a non-tanker only defers briefly to a nearby tanker;
/// if the tanker does not claim the target within the window, non-tankers take it so work never stalls.
/// </summary>
public sealed class TankerDeferralTracker
{
    private const int PruneThreshold = 128;

    private readonly Dictionary<(int MapId, int TargetKey), int> _firstDeferredTick = new();
    private readonly List<(int MapId, int TargetKey)> _pruneBuffer = new();
    private readonly int _deferralWindowTicks;
    private readonly int _starvationGraceTicks;

    public TankerDeferralTracker(
        int deferralWindowTicks = TankerWorkPriorityRules.DefaultDeferralWindowTicks,
        int starvationGraceTicks = TankerWorkPriorityRules.DefaultStarvationGraceTicks)
    {
        _deferralWindowTicks = deferralWindowTicks;
        _starvationGraceTicks = starvationGraceTicks;
    }

    public int TrackedCount => _firstDeferredTick.Count;

    public bool IsInStarvationGraceWindow(int mapId, int targetKey, int currentTick)
    {
        (int, int) key = (mapId, targetKey);
        if (!_firstDeferredTick.TryGetValue(key, out int firstTick))
        {
            return false;
        }

        int elapsed = currentTick - firstTick;
        if (elapsed < 0 || elapsed >= _deferralWindowTicks + _starvationGraceTicks)
        {
            _firstDeferredTick.Remove(key);
            return false;
        }

        return elapsed >= _deferralWindowTicks;
    }

    public void RecordDeferral(int mapId, int targetKey, int currentTick)
    {
        if (_firstDeferredTick.Count >= PruneThreshold)
        {
            PruneExpired(currentTick);
        }

        (int, int) key = (mapId, targetKey);
        if (!_firstDeferredTick.ContainsKey(key))
        {
            _firstDeferredTick[key] = currentTick;
        }
    }

    public void PruneExpired(int currentTick)
    {
        _pruneBuffer.Clear();
        int expiry = _deferralWindowTicks + _starvationGraceTicks;
        foreach (KeyValuePair<(int MapId, int TargetKey), int> kvp in _firstDeferredTick)
        {
            int elapsed = currentTick - kvp.Value;
            if (elapsed < 0 || elapsed >= expiry)
            {
                _pruneBuffer.Add(kvp.Key);
            }
        }

        for (int i = 0; i < _pruneBuffer.Count; i++)
        {
            _firstDeferredTick.Remove(_pruneBuffer[i]);
        }
    }

    public void Clear()
    {
        _firstDeferredTick.Clear();
    }
}
