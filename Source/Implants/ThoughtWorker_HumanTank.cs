using HumanTanker.Mod;
using RimWorld;
using Verse;

namespace HumanTanker.Implants;

public sealed class ThoughtWorker_HumanTank : ThoughtWorker
{
    protected override ThoughtState CurrentStateInternal(Pawn p)
    {
        if (!HumanTankerMod.Settings.EnableMoodThought || !TankUtility.HasTank(p))
        {
            return ThoughtState.Inactive;
        }

        bool likesBodyMods = p.story?.traits?.HasTrait(TraitDefOf.Transhumanist) == true;
        if (!likesBodyMods && ModsConfig.IdeologyActive && p.Ideo != null)
        {
            MemeDef? transhumanistMeme = DefDatabase<MemeDef>.GetNamedSilentFail("Transhumanist");
            likesBodyMods = transhumanistMeme != null && p.Ideo.HasMeme(transhumanistMeme);
        }

        return ThoughtState.ActiveAtStage(likesBodyMods ? 1 : 0);
    }
}
