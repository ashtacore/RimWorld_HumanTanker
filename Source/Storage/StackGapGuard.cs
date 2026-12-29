using System;
using System.Reflection;
using Verse;

namespace HumanTanker.Storage;

/// <summary>
/// Defensive zero-dependency guard ensuring Stack Gap's cached vanilla ITab_Storage fields
/// cannot bleed into Human Tanker's custom ITab_TankStorage when ThingFilterUI draws.
/// Uses Verse.GenTypes rather than HarmonyLib so UI rendering stays decoupled from Harmony.
/// </summary>
public static class StackGapGuard
{
    private const BindingFlags StaticAll = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static bool _resolved;
    private static FieldInfo? _catchedSettingsField;
    private static FieldInfo? _catchedParentField;

    public static void ClearStaleStackGapCache()
    {
        if (!_resolved)
        {
            _resolved = true;
            Type? patchFillTabType = GenTypes.GetTypeInAnyAssembly("StorageUpperBound.PatchFillTab");
            if (patchFillTabType != null)
            {
                _catchedSettingsField = patchFillTabType.GetField("CatchedSettings", StaticAll);
                _catchedParentField = patchFillTabType.GetField("CatchedIStoreSettingsParent", StaticAll);
            }
        }

        _catchedSettingsField?.SetValue(null, null);
        _catchedParentField?.SetValue(null, null);
    }
}
