using Barotrauma;
using Barotrauma.Plugins;
using HarmonyLib;
using System.Collections;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>
/// 改写哨站管理界面顶部资源卡片的数字（DLC 的 <c>OutpostManagementUI.GetResourceIndicatorLabel</c>）：
/// <list type="bullet">
/// <item>消耗/产出类：把「每班次速率」换成「本回合累计」，形如 <c>(-10[5⏳])</c>；一班都没过时保持原样 <c>(-2/⏳)</c>。</item>
/// <item>研究点：保留原 <c>+1/⏳</c>，再补一行 <c>(+10/⏳)</c> 表示全部己方哨站每班次的总产出。</item>
/// </list>
/// 界面自身每 5 秒会重新调用该方法刷新，班次结束时再主动触发一次，即可做到「每班更新一次」。
/// </summary>
internal static class OutpostResourceLabelPatch
{
    /// <summary>累计格式里代表「过了几个班次」的那段，形如 5‖icon:timestep‖。</summary>
    private const string ShiftCountFormat = "{0}‖icon:timestep‖";

    private static bool patched;

    private static Type? uiType;

    private static FieldInfo? instanceField;

    private static MethodInfo? updateIndicatorsMethod;

    private static MethodInfo? generationMethod;

    private static MethodInfo? formatAmountMethod;

    private static Type? outpostDataType;

    private static MethodInfo? getOutpostDataMethod;

    private static PropertyInfo? isPlayerOwnedProperty;

    private static FieldInfo? resourceGeneratorsField;

    private static FieldInfo? producedResourcesField;

    private static PropertyInfo? producedIdentifierProperty;

    private static PropertyInfo? producedAmountProperty;

    private static PropertyInfo? isActiveProperty;

    /// <summary><c>PersistentOutpostData.ResourceManager</c>，用于判断产出是否触达上限。</summary>
    private static PropertyInfo? resourceManagerProperty;

    /// <summary><c>Resource.Identifier</c>（等价于 Prefab.Identifier）。</summary>
    private static PropertyInfo? resourceIdentifierProperty;

    /// <summary><c>ProducedResource.IsBelowMaxItemCount</c>；1.29.3 新增，缺失时为 null。</summary>
    private static MethodInfo? isBelowMaxItemCountMethod;

    private static Type? producedResourceType;

    private static bool resolved;

    /// <summary>解析失败后的重试间隔（秒）。</summary>
    private const float ResolveRetryInterval = 3f;

    private static float nextResolveAttempt;

    private static bool loggedTargetMissing;

    /// <summary>DLC 可能晚于本插件加载：每帧重试安装，成功后仅剩一次布尔判断。</summary>
    internal static void InstallWithRetry(ISimpleHookService hooks)
    {
        Install();
        hooks.RegisterHook<PluginOnPreUpdateDelegate>((float _) => Install());
    }

    internal static void Install()
    {
        if (patched)
        {
            return;
        }

        try
        {
            if (!Resolve() || uiType is null)
            {
                return;
            }

            MethodInfo? target = uiType.GetMethod(
                "GetResourceIndicatorLabel", BindingFlags.NonPublic | BindingFlags.Instance);
            if (target is null)
            {
                if (!loggedTargetMissing)
                {
                    loggedTargetMissing = true;
                    PluginCore.LogError("Resource indicator label patch skipped: target method not found.");
                }

                return;
            }

            ResolveCappedSupport(target);
            PluginCore.Patch(target, nameof(Postfix), postfix: true);
            patched = true;

            // 班次结束时立刻刷新一次卡片，不用等界面自带的 5 秒轮询
            WorkShiftTicker.ShiftCompleted -= OnShiftCompleted;
            WorkShiftTicker.ShiftCompleted += OnShiftCompleted;
        }
        catch (Exception e)
        {
            PluginCore.LogError("Failed to patch resource indicator labels: " + e.Message);
        }
    }

    /// <summary>立即重算一次卡片（班次结束时由派发器或服务端状态广播触发）。</summary>
    internal static void RefreshNow()
    {
        try
        {
            if (instanceField?.GetValue(null) is not { } ui || updateIndicatorsMethod is null)
            {
                return;
            }

            updateIndicatorsMethod.Invoke(ui, null);
        }
        catch
        {
            // 界面没打开或状态不完整时忽略
        }
    }

    private static void OnShiftCompleted(int shiftIndex) => RefreshNow();

    /// <summary>后置补丁：替换 / 追加卡片文本。失败时原样返回，不影响原版界面。</summary>
    private static void Postfix(object __instance, object __0, bool __2, ref RichString __result)
    {
        try
        {
            if (Plugin.Config is null)
            {
                return;
            }

            string amountText = FormatAmount(GetAmount(__0));

            if (__2)
            {
                // 研究点：只有当「有多个哨站都在产出研究点」时才补一行总产出，
                // 否则两行数值完全一样，没有显示意义。
                Location? current = GetLocation(__0);
                (float others, int otherOutposts) = SumResearchPerShift(current);

                // 原版 GetResourceGenerationForResource 对研究点已经把其它哨站算进去了，
                // 这里减掉别处产出，第一行就变成「本哨站」的每班次产出。
                float total = GetRate(__instance, __0);
                float own = MathF.Max(0f, total - others);

                int providers = otherOutposts + (MathUtils.NearlyEqual(own, 0f) ? 0 : 1);
                if (providers < 2)
                {
                    return;
                }

                string baseLine = MathUtils.NearlyEqual(own, 0f)
                    ? amountText
                    : TextManager.GetWithVariable(
                        "outpostbuilderui.pertickformat", "[generation]", WithSign(own)).Value;

                __result = RichString.Rich($"{baseLine}\n{TextManager.GetWithVariable(
                    "workshift.ui.researchtotal", "[generation]", WithSign(total)).Value}");
                return;
            }

            int shifts = WorkShiftTicker.SettledShifts;
            float rate = GetRate(__instance, __0);
            bool capped = IsProductionCapped(__0);
            string capNote = WorkShiftText.Get("workshift.ui.productioncapped");

            // 一班都没过，或者本来就没有净变化：保持原版显示，仅在触达上限时补一行提示
            if (shifts <= 0 || MathUtils.NearlyEqual(rate, 0f))
            {
                if (capped)
                {
                    __result = RichString.Rich($"{amountText}\n{capNote}");
                }

                return;
            }

            string cumulative = TextManager.GetWithVariables(
                "workshift.ui.cumulative",
                ("[value]", amountText),
                ("[generation]", WithSign(rate * shifts)),
                ("[shifts]", string.Format(ShiftCountFormat, shifts))).Value;

            __result = RichString.Rich(capped ? $"{cumulative}\n{capNote}" : cumulative);
        }
        catch
        {
            // 保持原版文本
        }
    }

    private static string WithSign(float value)
        => (value > 0f ? "+" : string.Empty) + FormatAmount(value);

    private static float GetRate(object ui, object resource)
    {
        if (generationMethod?.Invoke(ui, new[] { resource }) is not { } tuple)
        {
            return 0f;
        }

        Type tupleType = tuple.GetType();
        float decrease = tupleType.GetField("Item1")?.GetValue(tuple) is float d ? d : 0f;
        float increase = tupleType.GetField("Item2")?.GetValue(tuple) is float i ? i : 0f;
        return increase - decrease;
    }

    private static float GetAmount(object resource)
        => resource.GetType().GetProperty("Amount", BindingFlags.Public | BindingFlags.Instance)
               ?.GetValue(resource) is float amount
            ? amount
            : 0f;

    /// <summary>资源所属哨站；读不到时返回 null。</summary>
    private static Location? GetLocation(object resource)
        => resource.GetType().GetProperty("Location", BindingFlags.Public | BindingFlags.Instance)
               ?.GetValue(resource) as Location;

    private static string FormatAmount(float amount)
        => formatAmountMethod?.Invoke(null, new object[] { amount }) as string ?? amount.ToString("0.#");

    /// <summary>
    /// 汇总己方哨站的研究点每班次产出，并统计「确实在产出研究点」的哨站数量。
    /// <paramref name="exclude"/> 用于排除本哨站，从而单独拿到别处的贡献。
    /// </summary>
    private static (float Sum, int OutpostCount) SumResearchPerShift(Location? exclude = null)
    {
        if (GameMain.GameSession?.Campaign?.Map is not { } map
            || getOutpostDataMethod is null
            || isPlayerOwnedProperty is null
            || resourceGeneratorsField is null
            || producedResourcesField is null
            || producedIdentifierProperty is null
            || producedAmountProperty is null
            || isActiveProperty is null)
        {
            return (0f, 0);
        }

        float total = 0f;
        int outpostCount = 0;

        foreach (Location location in map.Locations)
        {
            if (exclude is not null && location == exclude)
            {
                continue;
            }

            object? data = getOutpostDataMethod.Invoke(null, new object[] { location });
            if (data is null || isPlayerOwnedProperty.GetValue(data) is not true)
            {
                continue;
            }

            if (resourceGeneratorsField.GetValue(data) is not IEnumerable generators)
            {
                continue;
            }

            float outpostSum = 0f;

            foreach (object? generator in generators)
            {
                if (generator is null || isActiveProperty.GetValue(generator) is not true)
                {
                    continue;
                }

                if (producedResourcesField.GetValue(generator) is not IEnumerable produced)
                {
                    continue;
                }

                foreach (object? item in produced)
                {
                    if (item is null
                        || producedIdentifierProperty.GetValue(item) is not Identifier id
                        || id != PluginCore.Ids.ResearchPoints)
                    {
                        continue;
                    }

                    if (producedAmountProperty.GetValue(item) is float amount)
                    {
                        outpostSum += amount;
                    }
                }
            }

            // 只有真的产出研究点的哨站才计数，避免「有多个哨站但只有一个在研究」被算成两个
            if (outpostSum > 0f)
            {
                total += outpostSum;
                outpostCount++;
            }
        }

        return (total, outpostCount);
    }

    private static bool Resolve()
    {
        if (resolved)
        {
            return true;
        }

        float now = (float)Timing.TotalTimeUnpaused;
        if (now < nextResolveAttempt)
        {
            return false;
        }

        nextResolveAttempt = now + ResolveRetryInterval;

        Type? managementUiType = PluginCore.FindType(PluginCore.TypeNames.OutpostManagementUI);
        Type? outpostDataCandidate = PluginCore.FindType(PluginCore.TypeNames.PersistentOutpostData);
        Type? generatorType = PluginCore.FindType(PluginCore.TypeNames.ResourceGenerator);
        Type? resourcesUiType = PluginCore.FindType(PluginCore.TypeNames.OutpostResourcesUI);

        if (managementUiType is null || outpostDataCandidate is null
            || generatorType is null || resourcesUiType is null)
        {
            return false;
        }

        uiType = managementUiType;
        outpostDataType = outpostDataCandidate;

        instanceField = uiType.GetField("Instance", BindingFlags.Public | BindingFlags.Static);
        updateIndicatorsMethod = uiType.GetMethod(
            "UpdateResourceIndicatorVisibilities", BindingFlags.NonPublic | BindingFlags.Instance);
        generationMethod = uiType.GetMethod(
            "GetResourceGenerationForResource", BindingFlags.Public | BindingFlags.Instance);
        formatAmountMethod = resourcesUiType.GetMethod(
            "FormatAmount", BindingFlags.Public | BindingFlags.Static);

        getOutpostDataMethod = outpostDataType.GetMethod(
            "GetPersistentOutpostData", BindingFlags.Public | BindingFlags.Static);
        isPlayerOwnedProperty = outpostDataType.GetProperty(
            "IsPlayerOwned", BindingFlags.Public | BindingFlags.Instance);
        resourceGeneratorsField = outpostDataType.GetField(
            "ResourceGenerators", BindingFlags.Public | BindingFlags.Instance);

        isActiveProperty = generatorType.GetProperty("IsActive", BindingFlags.Public | BindingFlags.Instance);
        producedResourcesField = generatorType.GetField(
            "ProducedResourcesList", BindingFlags.Public | BindingFlags.Instance);

        Type? producedType = producedResourcesField is { FieldType.IsGenericType: true }
            ? producedResourcesField.FieldType.GetGenericArguments().FirstOrDefault()
            : null;
        producedResourceType = producedType;
        producedIdentifierProperty = producedType?.GetProperty("Identifier", BindingFlags.Public | BindingFlags.Instance);
        producedAmountProperty = producedType?.GetProperty("Amount", BindingFlags.Public | BindingFlags.Instance);

        bool ready = instanceField is not null
                     && generationMethod is not null
                     && formatAmountMethod is not null
                     && getOutpostDataMethod is not null
                     && isPlayerOwnedProperty is not null
                     && resourceGeneratorsField is not null
                     && producedResourcesField is not null
                     && producedIdentifierProperty is not null;

        resolved = ready;
        return ready;
    }

    /// <summary>
    /// 解析「产出已达上限」判定所需的成员。1.29.3 之前不存在这些成员，缺失时相关判定直接返回 false，
    /// 界面退回原版行为。
    /// </summary>
    private static void ResolveCappedSupport(MethodInfo target)
    {
        try
        {
            Type? resourceType = target.GetParameters().FirstOrDefault()?.ParameterType;
            resourceIdentifierProperty = resourceType?.GetProperty(
                "Identifier", BindingFlags.Public | BindingFlags.Instance);
            resourceManagerProperty = outpostDataType?.GetProperty(
                "ResourceManager", BindingFlags.Public | BindingFlags.Instance);
            isBelowMaxItemCountMethod = producedResourceType?.GetMethod(
                "IsBelowMaxItemCount", BindingFlags.Public | BindingFlags.Instance);
        }
        catch (Exception e)
        {
            PluginCore.LogError("Failed to resolve production cap support: " + e.Message);
        }
    }

    /// <summary>
    /// 该资源的产出是否已经触达 <c>MaxItemCount</c> 上限。
    /// 新版 <c>GetResourceGenerationForResource</c> 会把已达上限的产出一并过滤掉，
    /// 于是净速率变 0 —— 与「本来就没有产出」无法区分，这里单独判定以便界面给出提示。
    /// </summary>
    private static bool IsProductionCapped(object resource)
    {
        if (resourceIdentifierProperty is null
            || resourceManagerProperty is null
            || isBelowMaxItemCountMethod is null
            || getOutpostDataMethod is null
            || resourceGeneratorsField is null
            || producedResourcesField is null
            || producedIdentifierProperty is null)
        {
            return false;
        }

        if (resourceIdentifierProperty.GetValue(resource) is not Identifier identifier
            || GetLocation(resource) is not { } location
            || getOutpostDataMethod.Invoke(null, new object[] { location }) is not { } data
            || resourceManagerProperty.GetValue(data) is not { } manager
            || resourceGeneratorsField.GetValue(data) is not IEnumerable generators)
        {
            return false;
        }

        object?[] args = { manager, false };

        foreach (object? generator in generators)
        {
            if (producedResourcesField.GetValue(generator) is not IEnumerable produced)
            {
                continue;
            }

            foreach (object? item in produced)
            {
                if (item is null
                    || producedIdentifierProperty.GetValue(item) is not Identifier id
                    || id != identifier)
                {
                    continue;
                }

                if (isBelowMaxItemCountMethod.Invoke(item, args) is false)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
