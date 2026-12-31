using HumanTanker.Mod;
using RimWorld;
using Verse;

namespace HumanTanker.Implants;

public sealed class ThoughtWorker_HumanTank : ThoughtWorker
{
    private static bool _transhumanistMemeResolved;
    private static MemeDef? _transhumanistMeme;

    private static MemeDef? TranshumanistMeme
    {
        get
        {
            if (!_transhumanistMemeResolved)
            {
                _transhumanistMemeResolved = true;
                _transhumanistMeme = DefDatabase<MemeDef>.GetNamedSilentFail("Transhumanist");
            }

            return _transhumanistMeme;
        }
    }

    protected override ThoughtState CurrentStateInternal(Pawn p)
    {
        if (!HumanTankerMod.Settings.EnableMoodThought || !TankUtility.HasTank(p))
        {
            return ThoughtState.Inactive;
        }

        bool likesBodyMods = p.story?.traits?.HasTrait(TraitDefOf.Transhumanist) == true;
        if (!likesBodyMods && ModsConfig.IdeologyActive && p.Ideo != null)
        {
            MemeDef? transhumanistMeme = TranshumanistMeme;
            likesBodyMods = transhumanistMeme != null && p.Ideo.HasMeme(transhumanistMeme);
        }

        return ThoughtState.ActiveAtStage(likesBodyMods ? 1 : 0);
    }
}
