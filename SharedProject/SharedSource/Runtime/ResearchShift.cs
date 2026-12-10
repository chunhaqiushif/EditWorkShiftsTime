using Barotrauma;
using HarmonyLib;
using System.Collections;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>研究点数改为按工作班次结算：班次结束时对每个己方哨站跑一次原版生成逻辑，世界步那次跳过。</summary>
internal static partial class PluginCore
{
    private static readonly Dictionary<Identifier, float> diminishingReturns = new();

    /// <summary>本模组主动触发时为 true，用于放行被补丁拦截的生成器。</summary>
    private static bool manualTick;

    /// <summary>是否已成功解析并缓存 DLC 反射信息；只有解析成功才置位。</summary>
    private static bool researchResolved;

    /// <summary>补丁是否已挂载。</summary>
    private static bool researchPatched;

    private static Type? researchOutpostType;

    private static MethodInfo? researchGetDataMethod;

    private static PropertyInfo? researchIsOwnedProperty;

    /// <summary>PersistentOutpostData.ResourceGenerators 是公有字段（readonly List），不是属性。</summary>
    private static FieldInfo? researchGeneratorsField;

    private static MethodInfo? researchHasOutpostMethod;

    private static PropertyInfo? researchMapLocations;

    private static FieldInfo? researchProducedField;

    private static PropertyInfo? researchProducedIdProperty;

    private static MethodInfo? researchTickMethod;

    internal static void RegisterResearchShift()
    {
        WorkShiftTicker.ShiftCompleted -= OnShiftCompleted;
        WorkShiftTicker.ShiftCompleted += OnShiftCompleted;
        InstallResearchPatch();
    }

    /// <summary>内容加载完成后再尝试一次：DLC 程序集可能在插件 Init 之后才可解析。</summary>
    internal static void InstallResearchPatch()
    {
        if (researchPatched)
        {
            return;
        }

        if (!ResolveResearch() || researchTickMethod is null)
        {
            // DLC 程序集尚未加载：Init / OnContentLoaded 时很常见。
            // 这里不能标记为已装，否则永远不会再重试——而 OnShiftCompleted 会重新解析成功，
            // 结果就是「模组自己加点正常、原版那次没人拦」，表现为一次班次加 2 点。
            return;
        }

        researchPatched = true;
        Patch(researchTickMethod, nameof(SkipGeneratorTick));
    }

    private static void OnShiftCompleted(int shiftIndex)
    {
        try
        {
            if (!IsAuthority)
            {
                return;
            }

            if (Plugin.Config?.ResearchBilledPerShift != true)
            {
                return;
            }

            // 兜底：若 Init / OnContentLoaded 时 DLC 尚未加载，拦截补丁此时才装得上
            InstallResearchPatch();

            if (!ResolveResearch())
            {
                return;
            }

            if (GameMain.GameSession?.Campaign?.Map is not { } map
                || researchMapLocations?.GetValue(map) is not IEnumerable locations)
            {
                return;
            }

            manualTick = true;
            try
            {
                foreach (object? location in locations)
                {
                    if (location is null || researchHasOutpostMethod?.Invoke(location, null) is not true)
                    {
                        continue;
                    }

                    object? data = researchGetDataMethod?.Invoke(null, new[] { location });
                    if (data is null || researchIsOwnedProperty?.GetValue(data) is not true)
                    {
                        continue;
                    }

                    TickGenerators(data);
                }
            }
            finally
            {
                manualTick = false;
            }
        }
        catch (Exception e)
        {
            LogError("Research shift generation failed: " + e.Message);
        }
    }

    /// <summary>对该哨站每个产出研究点的生成器各跑一次原版 Tick。</summary>
    private static int TickGenerators(object data)
    {
        if (researchGeneratorsField?.GetValue(data) is not IEnumerable generators || researchTickMethod is null)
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
            researchTickMethod.Invoke(generator, args);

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
        if (researchProducedField?.GetValue(generator) is not IEnumerable produced
            || researchProducedIdProperty is null)
        {
            return false;
        }

        foreach (object? item in produced)
        {
            if (item is not null
                && researchProducedIdProperty.GetValue(item) is Identifier id
                && id == Ids.ResearchPoints)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>拦截 DLC 的生成器步进：开关开启且非本模组触发时，跳过研究点产出。</summary>
    private static bool SkipGeneratorTick(object __instance)
    {
        try
        {
            bool produces = ProducesResearchPoints(__instance);
            bool allow = manualTick
                         || Plugin.Config?.ResearchBilledPerShift != true
                         || !produces;

            return allow;
        }
        catch (Exception e)
        {
            LogError("Research generation hook failed: " + e.Message);
            return true;
        }
    }

    /// <summary>
    /// 反射解析 DLC 成员。注意：只有全部解析成功才置 <see cref="researchResolved"/>，
    /// 否则 <see cref="InstallResearchPatch"/> 在 OnContentLoaded 里的重试会因为缓存失败而永远不再尝试。
    /// </summary>
    private static bool ResolveResearch()
    {
        if (researchResolved)
        {
            return researchTickMethod is not null;
        }

        researchOutpostType = FindType(TypeNames.PersistentOutpostData);
        if (researchOutpostType is null)
        {
            return false;
        }

        // 生成器类型必须来自同一程序集，避免 Client/Server 两份同名 DLC 类型混用
        Type? generatorType = TypeFromAssembly(researchOutpostType.Assembly, TypeNames.ResourceGenerator)
                              ?? FindType(TypeNames.ResourceGenerator);
        if (generatorType is null)
        {
            return false;
        }

        researchGetDataMethod = researchOutpostType.GetMethod(
            "GetPersistentOutpostData", BindingFlags.Public | BindingFlags.Static);
        researchIsOwnedProperty = researchOutpostType.GetProperty(
            "IsPlayerOwned", BindingFlags.Public | BindingFlags.Instance);

        // 关键：ResourceGenerators 是 public readonly 字段，用 GetProperty 会永远拿到 null
        researchGeneratorsField = researchOutpostType.GetField(
            "ResourceGenerators", BindingFlags.Public | BindingFlags.Instance);

        researchHasOutpostMethod = typeof(Location).GetMethod(
            "HasOutpost", BindingFlags.Public | BindingFlags.Instance);
        researchMapLocations = typeof(Map).GetProperty(
            "Locations", BindingFlags.Public | BindingFlags.Instance);

        researchProducedField = generatorType.GetField(
            "ProducedResourcesList", BindingFlags.Public | BindingFlags.Instance);

        // ProducedResource 是 ResourceGenerator 的嵌套 record struct，直接按字段元素类型取更可靠
        Type? producedType = researchProducedField is { FieldType.IsGenericType: true }
            ? researchProducedField.FieldType.GetGenericArguments().FirstOrDefault()
            : null;
        researchProducedIdProperty = producedType?.GetProperty(
            "Identifier", BindingFlags.Public | BindingFlags.Instance);

        researchTickMethod = generatorType
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(m =>
            {
                ParameterInfo[] parameters = m.GetParameters();
                return m.Name == "Tick"
                       && parameters.Length == 2
                       && parameters[0].ParameterType == researchOutpostType
                       && parameters[1].ParameterType == typeof(Dictionary<Identifier, float>).MakeByRefType();
            });

        researchResolved = researchTickMethod is not null
                           && researchGetDataMethod is not null
                           && researchIsOwnedProperty is not null
                           && researchGeneratorsField is not null
                           && researchProducedField is not null
                           && researchProducedIdProperty is not null;

        return researchResolved;
    }
}
