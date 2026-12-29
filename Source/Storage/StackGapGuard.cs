using System;
using System.Reflection;
using HarmonyLib;

namespace HumanTanker.Storage;

/// <summary>
/// Defensive zero-dependency guard ensuring Stack Gap's cached vanilla ITab_Storage fields
/// cannot bleed into Human Tanker's custom ITab_TankStorage when ThingFilterUI draws.
/// </summary>
public static class StackGapGuard
{
    private static bool _resolved;
    private static FieldInfo? _catchedSettingsField;
    private static FieldInfo? _catchedParentField;

    public static void ClearStaleStackGapCache()
    {
        if (!_resolved)
        {
            _resolved = true;
            Type? patchFillTabType = AccessTools.TypeByName("StorageUpperBound.PatchFillTab");
            if (patchFillTabType != null)
            {
                _catchedSettingsField = AccessTools.Field(patchFillTabType, "CatchedSettings");
                _catchedParentField = AccessTools.Field(patchFillTabType, "CatchedIStoreSettingsParent");
            }
        }

        if (_catchedSettingsField != null && _catchedSettingsField.IsStatic)
        {
            _catchedSettingsField.SetValue(null, null);
        }

        if (_catchedParentField != null && _catchedParentField.IsStatic)
        {
            _catchedParentField.SetValue(null, null);
        }
    }
}
