using RimWorld;
using Verse;

namespace HumanTanker.Implants;

[DefOf]
public static class HumanTankerDefOf
{
    public static HediffDef HumanTanker_BasicTank = null!;
    public static HediffDef HumanTanker_DualTank = null!;
    public static HediffDef HumanTanker_DualTankKidneyCavity = null!;
    public static ThingDef HumanTanker_AutoFeedModule = null!;
    public static ThingDef HumanTanker_RefrigerationUnit = null!;
    public static ThingDef HumanTanker_CompressionValve = null!;
    public static ThingDef HumanTanker_FermentationModule = null!;
    public static ThingDef HumanTanker_MultiFeederManifold = null!;
    public static ThoughtDef HumanTanker_LivingTankThought = null!;
    public static BodyPartDef Stomach = null!;
    public static BodyPartDef Kidney = null!;

    static HumanTankerDefOf()
    {
        DefOfHelper.EnsureInitializedInCtor(typeof(HumanTankerDefOf));
    }
}
