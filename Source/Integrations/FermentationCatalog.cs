using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HumanTanker.Core;
using HumanTanker.Mod;
using HumanTanker.Storage;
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
            FieldInfo? noPowerField = processDefType.GetField("noPowerDestroysProgress", InstanceAll);
            FieldInfo? factoryField = processDefType.GetField("isFactoryProcess", InstanceAll);
            if (ingredientsField == null || resultsField == null || ticksField == null)
            {
                return 0;
            }

            FieldInfo? ingThingField = null;
            FieldInfo? ingCountField = null;
            FieldInfo? ingCategoryField = null;
            FieldInfo? ingPipeNetField = null;
            FieldInfo? resThingField = null;
            FieldInfo? resCountField = null;

            foreach (Def def in GenDefDatabase.GetAllDefsInDatabaseForDef(processDefType))
            {
                if (def == null)
                {
                    continue;
                }

                if (factoryField?.GetValue(def) is true)
                {
                    continue;
                }

                bool requiresPower = noPowerField?.GetValue(def) is true;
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
                resThingField ??= res.GetType().GetField("thing", InstanceAll);
                resCountField ??= res.GetType().GetField("count", InstanceAll);

                if (ingCategoryField?.GetValue(ing) != null || ingPipeNetField?.GetValue(ing) != null)
                {
                    continue;
                }

                ThingDef? inputDef = ingThingField?.GetValue(ing) as ThingDef;
                ThingDef? outputDef = resThingField?.GetValue(res) as ThingDef;
                if (inputDef == null || outputDef == null)
                {
                    continue;
                }

                int processTicks = ticksField.GetValue(def) is int rawTicks ? rawTicks : 0;
                if (ticksQualityField?.GetValue(def) is IList qualityTicks && qualityTicks.Count >= 3 && qualityTicks[2] is int normalTicks && normalTicks > 0)
                {
                    processTicks = normalTicks;
                }

                float baseDays = processTicks / (float)TankAttachmentLogic.TicksPerDay;
                float countNeeded = ingCountField?.GetValue(ing) is float needed && needed > 0f ? needed : 1f;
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
            FieldInfo? efficiencyField = processDefType.GetField("efficiency", InstanceAll);
            if (outputField == null || filterField == null || daysField == null)
            {
                return 0;
            }

            foreach (Def def in GenDefDatabase.GetAllDefsInDatabaseForDef(processDefType))
            {
                if (def == null)
                {
                    continue;
                }

                ThingDef? outputDef = outputField.GetValue(def) as ThingDef;
                ThingFilter? filter = filterField.GetValue(def) as ThingFilter;
                if (outputDef == null || filter == null || !outputDef.IsIngestible || !LiquidCatalog.IsStorableLiquid(outputDef))
                {
                    continue;
                }

                float processDays = daysField.GetValue(def) is float d ? d : 0f;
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
                            requiresPower: false,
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
