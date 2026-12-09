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

    private static bool diagnosed;

    private static bool diagnosedEvent;



    /// <summary>本模组主动触发时为 true，用于放行被补丁拦截的生成器。</summary>
    private static bool manual;

    /// <summary>是否已成功解析并缓存 DLC 反射信息；只有解析成功才置位。</summary>
    private static bool resolved;

    private static Type? outpostDataType;

    private static MethodInfo? getOutpostDataMethod;

    private static PropertyInfo? isPlayerOwnedProperty;

    /// <summary>PersistentOutpostData.ResourceGenerators 是公有字段（readonly List），不是属性。</summary>
    private static FieldInfo? resourceGeneratorsField;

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
        bool resolvedNow = Resolve();

        if (!diagnosedEvent)
        {
            diagnosedEvent = true;
            Plugin.DebugConsole.NewMessage(
                $"[WorkShift] research event: shift={shiftIndex} authority={IsAuthority} " +
                $"switch={Plugin.Config?.ResearchBilledPerShift == true} resolved={resolvedNow} tick={tickMethod is not null}",
                Microsoft.Xna.Framework.Color.White);
        }

        if (!IsAuthority || Plugin.Config?.ResearchBilledPerShift != true || !resolvedNow)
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

        int locationCount = 0, ownOutpostCount = 0, generatorCount = 0;

        manual = true;
        try
        {
            foreach (object? location in locations)
            {
                if (location is null)
                {
                    continue;
                }

                locationCount++;

                if (hasOutpostMethod?.Invoke(location, null) is not true)
                {
                    continue;
                }

                object? data = getOutpostDataMethod?.Invoke(null, new[] { location });
                if (data is null || isPlayerOwnedProperty?.GetValue(data) is not true)
                {
                    continue;
                }

                ownOutpostCount++;
                generatorCount += TickGenerators(data);
            }
        }
        catch (Exception e)
        {
            Plugin.DebugConsole.NewMessage("Research shift generation failed: " + e.Message, Microsoft.Xna.Framework.Color.Red);
        }
        finally
        {
            manual = false;
            if (!diagnosed)
            {
                diagnosed = true;
                Plugin.DebugConsole.NewMessage(
                    $"[WorkShift] research: locations={locationCount} ownOutposts={ownOutpostCount} researchGenerators={generatorCount} tick={(tickMethod is not null)}",
                    Microsoft.Xna.Framework.Color.White);
            }
        }
    }

    /// <summary>对该哨站每个产出研究点的生成器各跑一次原版 Tick。</summary>
    private static int TickGenerators(object data)
    {
        if (resourceGeneratorsField?.GetValue(data) is not IEnumerable generators || tickMethod is null)
        {
            return 0;
        }

        int count = 0;

        // 与原版一致：每个哨站共用一份递减收益表，按生成器顺序累积
        diminishingReturns.Clear();

        foreach (object? generator in generators)
        {
            if (generator is null || !ProducesResearchPoints(generator))
            {
                continue;
            }

            object?[] args = { data, diminishingReturns };
            count++;
            tickMethod.Invoke(generator, args);

            // Tick 通过 ref 传表，通常原地修改；若被整体替换才需要搬回来（注意不能清空自身）
            if (args[1] is Dictionary<Identifier, float> updated && !ReferenceEquals(updated, diminishingReturns))
            {
                diminishingReturns.Clear();
                foreach (KeyValuePair<Identifier, float> pair in updated)
                {
                    diminishingReturns[pair.Key] = pair.Value;
                }
            }
        }

        return count;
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
    private static bool patched;

    /// <summary>内容加载完成后再尝试一次：DLC 程序集可能在插件 Init 之后才可解析。</summary>
    internal static void TryPatch()
    {
        if (!patched)
        {
            PatchGeneratorTick();
        }
    }

    private static void PatchGeneratorTick()
    {
        try
        {
            if (patched || !Resolve() || tickMethod is null)
            {
                return;
            }

            patched = true;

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

    /// <summary>
    /// 反射解析 DLC 成员。注意：只有全部解析成功才置 <see cref="resolved"/>，
    /// 否则 <see cref="TryPatch"/> 在 OnContentLoaded 里的重试会因为缓存失败而永远不再尝试。
    /// </summary>
    private static bool Resolve()
    {
        if (resolved)
        {
            return tickMethod is not null;
        }

        outpostDataType = FindType("HomeAndHarbor.PersistentOutpostData");
        if (outpostDataType is null)
        {
            return false;
        }

        // 生成器类型必须来自同一程序集，避免 Client/Server 两份同名 DLC 类型混用
        Type? generatorType = outpostDataType.Assembly.GetType("HomeAndHarbor.ResourceGenerator", throwOnError: false)
                              ?? FindType("HomeAndHarbor.ResourceGenerator");
        if (generatorType is null)
        {
            return false;
        }

        getOutpostDataMethod = outpostDataType.GetMethod("GetPersistentOutpostData", BindingFlags.Public | BindingFlags.Static);
        isPlayerOwnedProperty = outpostDataType.GetProperty("IsPlayerOwned", BindingFlags.Public | BindingFlags.Instance);

        // 关键：ResourceGenerators 是 public readonly 字段，用 GetProperty 会永远拿到 null
        resourceGeneratorsField = outpostDataType.GetField("ResourceGenerators", BindingFlags.Public | BindingFlags.Instance);

        hasOutpostMethod = FindType("Barotrauma.Location")?.GetMethod("HasOutpost", BindingFlags.Public | BindingFlags.Instance);
        mapLocationsProperty = FindType("Barotrauma.Map")?.GetProperty("Locations", BindingFlags.Public | BindingFlags.Instance);

        producedResourcesField = generatorType.GetField("ProducedResourcesList", BindingFlags.Public | BindingFlags.Instance);

        // ProducedResource 是 ResourceGenerator 的嵌套 record struct，直接按字段元素类型取更可靠
        Type? producedType = producedResourcesField is { FieldType.IsGenericType: true }
            ? producedResourcesField.FieldType.GetGenericArguments().FirstOrDefault()
            : null;
        producedIdentifierProperty = producedType?.GetProperty("Identifier", BindingFlags.Public | BindingFlags.Instance);

        tickMethod = generatorType
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(m =>
            {
                ParameterInfo[] parameters = m.GetParameters();
                return m.Name == "Tick"
                       && parameters.Length == 2
                       && parameters[0].ParameterType == outpostDataType
                       && parameters[1].ParameterType == typeof(Dictionary<Identifier, float>).MakeByRefType();
            });

        bool ok = tickMethod is not null
                  && getOutpostDataMethod is not null
                  && isPlayerOwnedProperty is not null
                  && resourceGeneratorsField is not null
                  && producedResourcesField is not null
                  && producedIdentifierProperty is not null;

        if (!ok)
        {
            Plugin.DebugConsole.NewMessage(
                "[WorkShift] research reflection incomplete: " +
                $"outpostData={outpostDataType is not null} getOutpostData={getOutpostDataMethod is not null} " +
                $"isPlayerOwned={isPlayerOwnedProperty is not null} resourceGenerators={resourceGeneratorsField is not null} " +
                $"producedResources={producedResourcesField is not null} identifier={producedIdentifierProperty is not null} " +
                $"tick={tickMethod is not null}",
                Microsoft.Xna.Framework.Color.Yellow);
            return false;
        }

        resolved = true;
        return true;
    }

    /// <summary>按完整名称查找类型，找不到再退回短名匹配。</summary>
    private static Type? FindType(string name)
    {
        Type[] all = AppDomain.CurrentDomain.GetAssemblies().SelectMany(SafeGetTypes).ToArray();
        return all.FirstOrDefault(t => t.FullName == name) ?? all.FirstOrDefault(t => t.Name == name.Split('.').Last());
    }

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
