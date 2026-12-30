using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HumanTanker.Core;
using HumanTanker.Mod;
using HumanTanker.Storage;
using RimWorld;
using Verse;

namespace HumanTanker.Integrations;

/// <summary>
/// Startup data-driven fermentation catalog seeded with vanilla Wort -> Beer and enriched via
/// zero-dependency soft discovery of VEF PipeSystem.ProcessDef and ProcessorFramework.ProcessDef
/// liquid alcohol/beverage fermentations.
/// </summary>
[StaticConstructorOnStartup]
public static class FermentationCatalog
{
    private const BindingFlags InstanceAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const int MaxFilterInputsPerProcess = 4;

    private static readonly FermentationRegistry Registry = new();

    static FermentationCatalog()
    {
        int discoveredPipeSystem = DiscoverPipeSystemProcesses();
        int discoveredProcessorFramework = DiscoverProcessorFrameworkProcesses();

        if (discoveredPipeSystem > 0 || discoveredProcessorFramework > 0)
        {
            HumanTankerLog.Debug(
                $"FermentationCatalog discovered {discoveredPipeSystem} PipeSystem and {discoveredProcessorFramework} ProcessorFramework liquid fermentation recipe(s) ({Registry.Count} total).");
        }
    }

    public static bool IsFermentable(ThingDef? inputDef)
    {
        return inputDef != null && Registry.IsFermentable(inputDef.defName);
    }

    public static bool TryGetRecipe(ThingDef? inputDef, out FermentationRecipe recipe, out ThingDef? outputDef)
    {
        outputDef = null;
        if (inputDef == null || !Registry.TryGetRecipe(inputDef.defName, out recipe))
        {
            recipe = default;
            return false;
        }

        outputDef = DefDatabase<ThingDef>.GetNamedSilentFail(recipe.OutputDefName);
        return outputDef != null;
    }

    /// <summary>
    /// Indexes all buildings carrying a given CompProperties type that expose a `processes` list,
    /// mapping each hosted ProcessDef to whether at least one hosting building operates without positive power draw.
    /// </summary>
    private static Dictionary<Def, bool> BuildUnpoweredHostIndex(string compPropsTypeName, string processesFieldName)
    {
        Dictionary<Def, bool> unpoweredHostMap = new();
        Type? compPropsType = GenTypes.GetTypeInAnyAssembly(compPropsTypeName);
        if (compPropsType == null)
        {
            return unpoweredHostMap;
        }

        FieldInfo? processesField = compPropsType.GetField(processesFieldName, InstanceAll);
        if (processesField == null)
        {
            return unpoweredHostMap;
        }

        List<ThingDef> allThings = DefDatabase<ThingDef>.AllDefsListForReading;
        for (int i = 0; i < allThings.Count; i++)
        {
            ThingDef thingDef = allThings[i];
            if (thingDef?.comps == null || thingDef.comps.Count == 0)
            {
                continue;
            }

            CompProperties? matchingComp = null;
            bool requiresPower = false;
            for (int c = 0; c < thingDef.comps.Count; c++)
            {
                CompProperties? cp = thingDef.comps[c];
                if (cp == null)
                {
                    continue;
                }

                if (compPropsType.IsInstanceOfType(cp))
                {
                    matchingComp = cp;
                }

                if (cp is CompProperties_Power powerProps && powerProps.PowerConsumption > 0f)
                {
                    requiresPower = true;
                }
            }

            if (matchingComp == null || processesField.GetValue(matchingComp) is not IList processes)
            {
                continue;
            }

            bool buildingIsUnpowered = !requiresPower;
            for (int p = 0; p < processes.Count; p++)
            {
                if (processes[p] is not Def procDef)
                {
                    continue;
                }

                if (unpoweredHostMap.TryGetValue(procDef, out bool existingUnpowered))
                {
                    if (buildingIsUnpowered && !existingUnpowered)
                    {
                        unpoweredHostMap[procDef] = true;
                    }
                }
                else
                {
                    unpoweredHostMap[procDef] = buildingIsUnpowered;
                }
            }
        }

        return unpoweredHostMap;
    }

    private static int DiscoverPipeSystemProcesses()
    {
        int added = 0;
        try
        {
            Type? processDefType = GenTypes.GetTypeInAnyAssembly("PipeSystem.ProcessDef");
            if (processDefType == null || !typeof(Def).IsAssignableFrom(processDefType))
            {
                return 0;
            }

            FieldInfo? ingredientsField = processDefType.GetField("ingredients", InstanceAll);
            FieldInfo? resultsField = processDefType.GetField("results", InstanceAll);
            FieldInfo? ticksField = processDefType.GetField("ticks", InstanceAll);
            FieldInfo? ticksQualityField = processDefType.GetField("ticksQuality", InstanceAll);
            FieldInfo? stopAtQualityField = processDefType.GetField("stopAtQuality", InstanceAll);
            FieldInfo? qualityField = processDefType.GetField("quality", InstanceAll);
            FieldInfo? noPowerField = processDefType.GetField("noPowerDestroysProgress", InstanceAll);
            FieldInfo? factoryField = processDefType.GetField("isFactoryProcess", InstanceAll);
            FieldInfo? useFirstAsStuffField = processDefType.GetField("useFirstIngredientAsOutputStuff", InstanceAll);
            if (ingredientsField == null || resultsField == null || ticksField == null)
            {
                return 0;
            }

            Dictionary<Def, bool> unpoweredHostMap = BuildUnpoweredHostIndex(
                "PipeSystem.CompProperties_AdvancedResourceProcessor",
                "processes");

            FieldInfo? ingThingField = null;
            FieldInfo? ingCountField = null;
            FieldInfo? ingCategoryField = null;
            FieldInfo? ingPipeNetField = null;
            FieldInfo? ingNutritionGetterField = null;
            FieldInfo? resThingField = null;
            FieldInfo? resCountField = null;
            FieldInfo? resWorkerClassField = null;

            foreach (Def def in GenDefDatabase.GetAllDefsInDatabaseForDef(processDefType))
            {
                if (def == null)
                {
                    continue;
                }

                if (factoryField?.GetValue(def) is true || useFirstAsStuffField?.GetValue(def) is true)
                {
                    continue;
                }

                bool requiresPower = noPowerField?.GetValue(def) is true
                    || (unpoweredHostMap.TryGetValue(def, out bool hasUnpoweredHost) && !hasUnpoweredHost);

                if (ingredientsField.GetValue(def) is not IList ingredients || ingredients.Count != 1)
                {
                    continue;
                }

                if (resultsField.GetValue(def) is not IList results || results.Count != 1)
                {
                    continue;
                }

                object? ing = ingredients[0];
                object? res = results[0];
                if (ing == null || res == null)
                {
                    continue;
                }

                ingThingField ??= ing.GetType().GetField("thing", InstanceAll);
                ingCountField ??= ing.GetType().GetField("countNeeded", InstanceAll);
                ingCategoryField ??= ing.GetType().GetField("thingCategory", InstanceAll);
                ingPipeNetField ??= ing.GetType().GetField("pipeNet", InstanceAll);
                ingNutritionGetterField ??= ing.GetType().GetField("nutritionGetter", InstanceAll);
                resThingField ??= res.GetType().GetField("thing", InstanceAll);
                resCountField ??= res.GetType().GetField("count", InstanceAll);
                resWorkerClassField ??= res.GetType().GetField("workerClass", InstanceAll);

                if (ingCategoryField?.GetValue(ing) != null || ingPipeNetField?.GetValue(ing) != null)
                {
                    continue;
                }

                if (resWorkerClassField?.GetValue(res) is Type workerType
                    && !string.Equals(workerType.FullName, "PipeSystem.ProcessDef+ResultWorker", StringComparison.Ordinal))
                {
                    continue;
                }

                ThingDef? inputDef = ingThingField?.GetValue(ing) as ThingDef;
                ThingDef? outputDef = resThingField?.GetValue(res) as ThingDef;
                if (inputDef == null || outputDef == null || outputDef.MadeFromStuff)
                {
                    continue;
                }

                IList? qualityTicks = ticksQualityField?.GetValue(def) as IList;
                bool hasTicksQuality = qualityTicks != null && qualityTicks.Count >= 3;
                if (!hasTicksQuality && stopAtQualityField?.GetValue(def) is true)
                {
                    if (qualityField?.GetValue(def) is QualityCategory targetQuality && targetQuality != QualityCategory.Normal)
                    {
                        continue;
                    }
                }

                int processTicks = ticksField.GetValue(def) is int rawTicks ? rawTicks : 0;
                if (hasTicksQuality && qualityTicks![2] is int normalTicks && normalTicks > 0)
                {
                    processTicks = normalTicks;
                }

                float baseDays = processTicks / (float)TankAttachmentLogic.TicksPerDay;
                float countNeeded = ingCountField?.GetValue(ing) is float needed && needed > 0f ? needed : 1f;
                if (ingNutritionGetterField?.GetValue(ing) is true)
                {
                    float unitNutrition = inputDef.GetStatValueAbstract(StatDefOf.Nutrition);
                    if (!float.IsFinite(unitNutrition) || unitNutrition <= 0f)
                    {
                        continue;
                    }

                    countNeeded = MathF.Max(1f, MathF.Floor(countNeeded / unitNutrition));
                }

                int resultCount = resCountField?.GetValue(res) is int count && count > 0 ? count : 1;
                float yieldRatio = resultCount / countNeeded;

                FermentationRecipe recipe = new(inputDef.defName, outputDef.defName, baseDays, yieldRatio);
                if (Registry.TryRegister(
                        recipe,
                        inputIsStorableLiquid: LiquidCatalog.IsStorableLiquid(inputDef),
                        outputIsStorableLiquid: LiquidCatalog.IsStorableLiquid(outputDef),
                        outputIsIngestible: outputDef.IsIngestible,
                        requiresPower: requiresPower,
                        isMultiIngredient: false))
                {
                    added++;
                }
            }
        }
        catch (Exception ex)
        {
            HumanTankerLog.Warning($"FermentationCatalog PipeSystem discovery encountered an error; vanilla fermentation remains active. Details: {ex.Message}");
        }

        return added;
    }

    private static int DiscoverProcessorFrameworkProcesses()
    {
        int added = 0;
        try
        {
            Type? processDefType = GenTypes.GetTypeInAnyAssembly("ProcessorFramework.ProcessDef");
            if (processDefType == null || !typeof(Def).IsAssignableFrom(processDefType))
            {
                return 0;
            }

            FieldInfo? outputField = processDefType.GetField("thingDef", InstanceAll);
            FieldInfo? filterField = processDefType.GetField("ingredientFilter", InstanceAll);
            FieldInfo? daysField = processDefType.GetField("processDays", InstanceAll);
            FieldInfo? usesQualityField = processDefType.GetField("usesQuality", InstanceAll);
            FieldInfo? qualityDaysField = processDefType.GetField("qualityDays", InstanceAll);
            FieldInfo? unpoweredFactorField = processDefType.GetField("unpoweredFactor", InstanceAll);
            FieldInfo? efficiencyField = processDefType.GetField("efficiency", InstanceAll);
            if (outputField == null || filterField == null || daysField == null)
            {
                return 0;
            }

            Dictionary<Def, bool> unpoweredHostMap = BuildUnpoweredHostIndex(
                "ProcessorFramework.CompProperties_Processor",
                "processes");

            FieldInfo? qualityNormalField = null;

            foreach (Def def in GenDefDatabase.GetAllDefsInDatabaseForDef(processDefType))
            {
                if (def == null)
                {
                    continue;
                }

                ThingDef? outputDef = outputField.GetValue(def) as ThingDef;
                ThingFilter? filter = filterField.GetValue(def) as ThingFilter;
                if (outputDef == null || outputDef.MadeFromStuff || filter == null || !outputDef.IsIngestible || !LiquidCatalog.IsStorableLiquid(outputDef))
                {
                    continue;
                }

                float unpoweredFactor = unpoweredFactorField?.GetValue(def) is float uf ? uf : 0f;
                bool requiresPower = unpoweredHostMap.TryGetValue(def, out bool hasUnpoweredHost)
                    && !hasUnpoweredHost
                    && (!float.IsFinite(unpoweredFactor) || unpoweredFactor <= 0f);

                float processDays = daysField.GetValue(def) is float d ? d : 0f;
                if (usesQualityField?.GetValue(def) is true)
                {
                    object? qualityDaysObj = qualityDaysField?.GetValue(def);
                    if (qualityDaysObj == null)
                    {
                        continue;
                    }

                    qualityNormalField ??= qualityDaysObj.GetType().GetField("normal", InstanceAll);
                    if (qualityNormalField?.GetValue(qualityDaysObj) is not float normalDays || !float.IsFinite(normalDays) || normalDays <= 0f)
                    {
                        continue;
                    }

                    processDays = normalDays;
                }

                float yieldRatio = efficiencyField?.GetValue(def) is float eff && eff > 0f ? eff : 1f;

                List<ThingDef> candidates = new(MaxFilterInputsPerProcess);
                bool tooBroad = false;
                foreach (ThingDef allowed in filter.AllowedThingDefs)
                {
                    if (allowed == null || allowed == outputDef)
                    {
                        continue;
                    }

                    if (candidates.Count >= MaxFilterInputsPerProcess)
                    {
                        tooBroad = true;
                        break;
                    }

                    candidates.Add(allowed);
                }

                if (tooBroad || candidates.Count == 0)
                {
                    continue;
                }

                for (int i = 0; i < candidates.Count; i++)
                {
                    ThingDef inputDef = candidates[i];
                    FermentationRecipe recipe = new(inputDef.defName, outputDef.defName, processDays, yieldRatio);
                    if (Registry.TryRegister(
                            recipe,
                            inputIsStorableLiquid: LiquidCatalog.IsStorableLiquid(inputDef),
                            outputIsStorableLiquid: true,
                            outputIsIngestible: true,
                            requiresPower: requiresPower,
                            isMultiIngredient: false))
                    {
                        added++;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            HumanTankerLog.Warning($"FermentationCatalog ProcessorFramework discovery encountered an error; vanilla fermentation remains active. Details: {ex.Message}");
        }

        return added;
    }
}
