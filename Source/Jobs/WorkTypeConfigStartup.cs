using HumanTanker.Mod;
using RimWorld;
using Verse;

namespace HumanTanker.Jobs;

[StaticConstructorOnStartup]
public static class WorkTypeConfigStartup
{
    static WorkTypeConfigStartup()
    {
        if (!HumanTankerMod.Settings.EnableDedicatedWorkTypes)
        {
            return;
        }

        if (HumanTankerJobDefOf.HumanTanker_TankFill != null && HumanTankerJobDefOf.HumanTanker_WorkGiver_FillTank != null)
        {
            HumanTankerJobDefOf.HumanTanker_TankFill.visible = true;
            HumanTankerJobDefOf.HumanTanker_WorkGiver_FillTank.workType = HumanTankerJobDefOf.HumanTanker_TankFill;
        }

        if (HumanTankerJobDefOf.HumanTanker_TankDispense != null && HumanTankerJobDefOf.HumanTanker_WorkGiver_DispenseTank != null)
        {
            HumanTankerJobDefOf.HumanTanker_TankDispense.visible = true;
            HumanTankerJobDefOf.HumanTanker_WorkGiver_DispenseTank.workType = HumanTankerJobDefOf.HumanTanker_TankDispense;
        }
    }
}
