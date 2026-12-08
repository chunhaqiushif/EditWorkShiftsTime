using Barotrauma;
using HarmonyLib;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>研究点数改为按工作班次结算：班次结束时对每个己方哨站跑一次原版生成逻辑，世界步那次跳过。</summary>
internal static class ResearchShift
{
    private static readonly Identifier ResearchPointsId = "researchpoints".ToIdentifier();

    private static readonly Dictionary<Identifier, float> diminishingReturns = new();

#if SERVER
    private static bool IsAuthority => true;
#else
    private static bool IsAuthority => GameMain.Client == null;
#endif

    /// <summary>本模组主动触发时为 true，用于放行被补丁拦截的生成器。</summary>
    private static bool manual;

    private static bool resolved;

    private static Type? outpostDataType;

    private static MethodInfo? getOutpostDataMethod;

    private static PropertyInfo? isPlayerOwnedProperty;

    private static PropertyInfo? resourceGeneratorsProperty;

    private static MethodInfo? hasOutpostMethod;

    private static PropertyInfo? mapLocationsProperty;

    private static FieldInfo? producedResourcesField;

    private static PropertyInfo? producedIdentifierProperty;

    private static MethodInfo? tickMethod;

    internal static void Register()
    {
        WorkShiftTicker.ShiftCompleted -= OnShiftCompleted;
        WorkShiftTicker.ShiftCompleted += OnShiftCompleted;
        PatchGeneratorTick();
    }

    private static void OnShiftCompleted(int shiftIndex)
    {
        if (!IsAuthority || Plugin.Config?.ResearchBilledPerShift != true || !Resolve())
        {
            return;
        }

        if (GameMain.GameSession?.Campaign is not { } campaign || campaign.Map is not { } map)
        {
            return;
        }

        if (mapLocationsProperty?.GetValue(map) is not IEnumerable locations)
        {
            return;
        }

        manual = true;
        try
        {
            foreach (object? location in locations)
            {
                if (location is null || hasOutpostMethod?.Invoke(location, null) is not true)
                {
                    continue;
                }

                object? data = getOutpostDataMethod?.Invoke(null, new[] { location });
                if (data is null || isPlayerOwnedProperty?.GetValue(data) is not true)
                {
                    continue;
                }

                TickGenerators(data);
            }
        }
        catch (Exception e)
        {
            Plugin.DebugConsole.NewMessage("Research shift generation failed: " + e.Message, Microsoft.Xna.Framework.Color.Red);
        }
        finally
        {
            manual = false;
        }
    }

    /// <summary>对该哨站每个产出研究点的生成器各跑一次原版 Tick。</summary>
    private static void TickGenerators(object data)
    {
        if (resourceGeneratorsProperty?.GetValue(data) is not IEnumerable generators || tickMethod is null)
        {
            return;
        }

        diminishingReturns.Clear();

        foreach (object? generator in generators)
        {
            if (generator is null || !ProducesResearchPoints(generator))
            {
                continue;
            }

            object?[] args = { data, diminishingReturns };
            tickMethod.Invoke(generator, args);

            if (args[1] is Dictionary<Identifier, float> updated)
            {
                diminishingReturns.Clear();
                foreach (KeyValuePair<Identifier, float> pair in updated)
                {
                    diminishingReturns[pair.Key] = pair.Value;
                }
            }
        }
    }

    private static bool ProducesResearchPoints(object generator)
    {
        if (producedResourcesField?.GetValue(generator) is not IEnumerable produced || producedIdentifierProperty is null)
        {
            return false;
        }

        foreach (object? item in produced)
        {
            if (item is not null && producedIdentifierProperty.GetValue(item) is Identifier id && id == ResearchPointsId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>拦截 DLC 的生成器步进：开关开启且非本模组触发时，跳过研究点产出。</summary>
    private static void PatchGeneratorTick()
    {
        try
        {
            if (!Resolve() || tickMethod is null)
            {
                return;
            }

            Harmony harmony = new("EditWorkShiftsTime.research");
            harmony.Patch(tickMethod, prefix: new HarmonyMethod(
                typeof(ResearchShift).GetMethod(nameof(SkipTick), BindingFlags.NonPublic | BindingFlags.Static)));
        }
        catch (Exception e)
        {
            Plugin.DebugConsole.NewMessage("Failed to patch research generation: " + e.Message, Microsoft.Xna.Framework.Color.Red);
        }
    }

    private static bool SkipTick(object __instance)
        => manual || Plugin.Config?.ResearchBilledPerShift != true || !ProducesResearchPoints(__instance)
            ? true
            : false;

    private static bool Resolve()
    {
        if (resolved)
        {
            return tickMethod is not null;
        }

        resolved = true;

        outpostDataType = FindType("PersistentOutpostData");
        Type? generatorType = FindType("ResourceGenerator");

        if (outpostDataType is null || generatorType is null)
        {
            return false;
        }

        getOutpostDataMethod = outpostDataType.GetMethod("GetPersistentOutpostData", BindingFlags.Public | BindingFlags.Static);
        isPlayerOwnedProperty = outpostDataType.GetProperty("IsPlayerOwned", BindingFlags.Public | BindingFlags.Instance);
        resourceGeneratorsProperty = outpostDataType.GetProperty("ResourceGenerators", BindingFlags.Public | BindingFlags.Instance);
        hasOutpostMethod = FindType("Location")?.GetMethod("HasOutpost", BindingFlags.Public | BindingFlags.Instance);
        mapLocationsProperty = FindType("Map")?.GetProperty("Locations", BindingFlags.Public | BindingFlags.Instance);

        producedResourcesField = generatorType.GetField("ProducedResourcesList", BindingFlags.Public | BindingFlags.Instance);
        tickMethod = generatorType.GetMethod("Tick", BindingFlags.Public | BindingFlags.Instance,
            null, new[] { outpostDataType, typeof(Dictionary<Identifier, float>).MakeGenericType(typeof(Identifier), typeof(float)).MakeByRefType() }, null);

        producedIdentifierProperty = FindType("ProducedResource")?.GetProperty("Identifier", BindingFlags.Public | BindingFlags.Instance);

        return tickMethod is not null;
    }

    private static Type? FindType(string name)
        => AppDomain.CurrentDomain.GetAssemblies()
            .SelectMany(SafeGetTypes)
            .FirstOrDefault(t => t.Name == name);

    private static IEnumerable<Type> SafeGetTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch
        {
            return Array.Empty<Type>();
        }
    }
}
