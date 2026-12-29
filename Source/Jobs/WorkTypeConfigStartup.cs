using System.Collections.Generic;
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

        EnableDedicatedWorkType(
            HumanTankerJobDefOf.HumanTanker_TankFill,
            HumanTankerJobDefOf.HumanTanker_WorkGiver_FillTank);
        EnableDedicatedWorkType(
            HumanTankerJobDefOf.HumanTanker_TankDispense,
            HumanTankerJobDefOf.HumanTanker_WorkGiver_DispenseTank);

        // Rebuild cached WorkTypeDef.workGiversByPriority lists (which ran before StaticConstructorOnStartup)
        WorkTypeDefOf.Hauling.workGiversByPriority.Remove(HumanTankerJobDefOf.HumanTanker_WorkGiver_FillTank);
        WorkTypeDefOf.Hauling.workGiversByPriority.Remove(HumanTankerJobDefOf.HumanTanker_WorkGiver_DispenseTank);
        HumanTankerJobDefOf.HumanTanker_TankFill.ResolveReferences();
        HumanTankerJobDefOf.HumanTanker_TankDispense.ResolveReferences();
    }

    private static void EnableDedicatedWorkType(WorkTypeDef? workType, WorkGiverDef? workGiver)
    {
        if (workType == null || workGiver == null)
        {
            return;
        }

        workType.visible = true;
        workGiver.workType = workType;

        // Ensure a Work tab PawnColumnDef exists for this WorkTypeDef since ImpliedPawnColumnDefs already ran
        string columnDefName = "WorkPriority_" + workType.defName;
        PawnColumnDef? column = DefDatabase<PawnColumnDef>.GetNamedSilentFail(columnDefName);
        if (column == null)
        {
            column = new PawnColumnDef
            {
                defName = columnDefName,
                workType = workType,
                moveWorkTypeLabelDown = false,
                workerClass = typeof(PawnColumnWorker_WorkPriority),
                sortable = true,
                modContentPack = workType.modContentPack
            };
            DefDatabase<PawnColumnDef>.Add(column);
        }

        List<PawnColumnDef>? columns = PawnTableDefOf.Work?.columns;
        if (columns != null && !columns.Contains(column))
        {
            int haulingIndex = columns.FindIndex(c => c.workType == WorkTypeDefOf.Hauling);
            if (haulingIndex >= 0)
            {
                columns.Insert(haulingIndex + 1, column);
            }
            else
            {
                columns.Add(column);
            }

            // Re-alternate Work tab header heights so adjacent work columns do not overlap
            bool moveDown = false;
            for (int i = 0; i < columns.Count; i++)
            {
                if (columns[i].workType != null)
                {
                    columns[i].moveWorkTypeLabelDown = moveDown;
                    moveDown = !moveDown;
                }
            }
        }
    }
}
