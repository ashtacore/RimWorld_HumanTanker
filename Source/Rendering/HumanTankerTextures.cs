using UnityEngine;
using Verse;

namespace HumanTanker.Rendering;

[StaticConstructorOnStartup]
public static class HumanTankerTextures
{
    public static readonly Texture2D VentGizmoIcon;

    static HumanTankerTextures()
    {
        VentGizmoIcon = ContentFinder<Texture2D>.Get("UI/HumanTanker_VentGizmo", reportFailure: false)
            ?? TexButton.Drop;
    }
}
