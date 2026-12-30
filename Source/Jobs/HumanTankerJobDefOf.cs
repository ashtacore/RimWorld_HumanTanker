using RimWorld;
using Verse;

namespace HumanTanker.Jobs;

[DefOf]
public static class HumanTankerJobDefOf
{
    public static JobDef HumanTanker_FillTank = null!;
    public static JobDef HumanTanker_DispenseTank = null!;
    public static JobDef HumanTanker_RefuelFromTank = null!;
    public static JobDef HumanTanker_DrawFromVat = null!;
    public static JobDef HumanTanker_FillFromPipeNet = null!;
    public static JobDef HumanTanker_PumpToPipeNet = null!;
    public static JobDef HumanTanker_FeedFromTanker = null!;
    public static JobDef HumanTanker_FeedOtherFromTank = null!;
    public static JobDef HumanTanker_RefuelFromVat = null!;
    public static WorkTypeDef HumanTanker_TankFill = null!;
    public static WorkTypeDef HumanTanker_TankDispense = null!;
    public static WorkGiverDef HumanTanker_WorkGiver_FillTank = null!;
    public static WorkGiverDef HumanTanker_WorkGiver_DispenseTank = null!;

    static HumanTankerJobDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(HumanTankerJobDefOf));
    }
}
