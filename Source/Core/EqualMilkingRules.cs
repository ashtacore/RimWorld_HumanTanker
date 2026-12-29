using System;
using System.Collections.Generic;

namespace HumanTanker.Core;

public static class EqualMilkingRules
{
    public static bool ShouldCaptureEqualMilkingYield(
        bool hasTank,
        bool isMachineMilking,
        bool milkAllowedByTank,
        float remainingCapacityLiters)
    {
        if (!hasTank || isMachineMilking || !milkAllowedByTank)
        {
            return false;
        }

        return float.IsFinite(remainingCapacityLiters) && remainingCapacityLiters > 0f;
    }

    /// <summary>
    /// Selects the PipeNet index matching a requested liquid on multi-net containers
    /// (such as Equal Milking's EM_MilkContainer holding both EM_MilkNet and EM_HumanMilkNet).
    /// </summary>
    public static int SelectMatchingNetIndex(string? preferredLiquidDefName, IReadOnlyList<string> netLiquidDefNames)
    {
        if (netLiquidDefNames.Count == 0)
        {
            return -1;
        }

        if (string.IsNullOrEmpty(preferredLiquidDefName))
        {
            return 0;
        }

        for (int i = 0; i < netLiquidDefNames.Count; i++)
        {
            if (string.Equals(netLiquidDefNames[i], preferredLiquidDefName, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// On buildings with endpoint comps (CompResourceStorage or CompConvertToThing, such as EM_MilkTap
    /// or EM_HumanMilkTap), ignore passive pass-through CompResource comps so cross-net taps do not leak.
    /// </summary>
    public static bool ShouldIncludePipeComp(bool buildingHasAnyEndpointComp, bool compIsEndpointComp)
    {
        return !buildingHasAnyEndpointComp || compIsEndpointComp;
    }
}
