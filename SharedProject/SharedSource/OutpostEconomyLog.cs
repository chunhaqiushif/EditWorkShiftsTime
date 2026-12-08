using Barotrauma;
using Microsoft.Xna.Framework;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>把班次燃料扣除逐条写入哨站经济日志（DLC 类型只能反射访问）。</summary>
internal static class OutpostEconomyLog
{
    /// <summary>与 DLC 发布版一致的日志保留步数。</summary>
    private const int MaxLogAge = 3;

    private static Type? outpostDataType;

    private static MethodInfo? getOutpostDataMethod;

    private static PropertyInfo? resourceManagerProperty;

    private static FieldInfo? logsField;

    private static PropertyInfo? logsProperty;

    private static MethodInfo? tryGetResourceMethod;

    private static Type? specialEntryType;

    private static MethodInfo? createEntryMethod;

    private static bool resolved;

    private static bool warned;

    private static bool diagnosed;


    private static PropertyInfo? managementInstanceProperty;

    private static PropertyInfo? overviewProperty;

    private static MethodInfo? overviewRefreshMethod;

    /// <summary>写入一条“消耗并减少”的经济日志；change 为负值，textTag 指定文案。</summary>
    internal static void Report(Identifier resourceIdentifier, float change, string textTag)
    {
        if (MathF.Abs(change) < 0.05f)
        {
            return;
        }

        try
        {
            if (!Resolve())
            {
                return;
            }

            if (GameMain.GameSession?.Campaign is not { } campaign || campaign.CurrentLocation is not { } location)
            {
                return;
            }

            if (campaign.Map is not { } map)
            {
                return;
            }

            object? data = getOutpostDataMethod!.Invoke(null, new object[] { location });
            if (data is null || resourceManagerProperty?.GetValue(data) is not { } manager)
            {
                return;
            }

            object?[] resourceArgs = { resourceIdentifier, null };
            if (tryGetResourceMethod!.Invoke(manager, resourceArgs) is not true || resourceArgs[1] is not { } resource)
            {
                return;
            }

            // oldValue = 0、newValue = change，使条目的变化量等于本次扣除量
            object? entry = createEntryMethod!.Invoke(
                null, new object?[] { textTag.ToIdentifier(), resource, 0f, change, null, null });
            if (entry is null)
            {
                return;
            }

            // 反应堆燃料与乙醇都是隐藏资源，条目默认被标记为调试专用；清掉标记才能进玩家日志
            entry.GetType().GetProperty("IsDebugOnly", BindingFlags.Public | BindingFlags.Instance)
                ?.SetValue(entry, false);

            object? logs = logsField is not null ? logsField.GetValue(data) : logsProperty?.GetValue(data);
            Type? logsType = logsField?.FieldType ?? logsProperty?.PropertyType;
            bool appended = Append(logs as IDictionary, logsType, map.WorldStepCount, entry);

            if (!diagnosed)
            {
                diagnosed = true;
                Plugin.DebugConsole.NewMessage(
                    $"[WorkShift] economy log: resource={resourceIdentifier} entry=ok appended={appended} step={map.WorldStepCount}",
                    Color.White);
            }
        }
        catch (Exception e)
        {
            if (warned)
            {
                return;
            }

            warned = true;
            Plugin.DebugConsole.NewMessage(
                "Failed to write the outpost economy log entry: " + e.Message, Color.Red);
        }
    }

    /// <summary>让已打开的哨站管理界面重建事件列表（DLC 类型，反射调用）。</summary>
    internal static void RefreshManagementUI()
    {
        try
        {
            if (!Resolve())
            {
                return;
            }

            if (managementInstanceProperty?.GetValue(null) is not { } instance
                || overviewProperty?.GetValue(instance) is not { } overview)
            {
                return;
            }

            overviewRefreshMethod?.Invoke(overview, null);
        }
        catch
        {
            // 界面未打开或 DLC 结构变化时忽略
        }
    }

/// <summary>直接追加到当前世界步的条目列表，跳过同桶合并，保证每班次一条。</summary>
    private static bool Append(IDictionary? logs, Type? logsType, int worldStep, object entry)
    {
        if (logs is null || logsType is null)
        {
            return false;
        }

        if (!logs.Contains(worldStep))
        {
            Type listType = logsType.GetGenericArguments()[1];
            if (Activator.CreateInstance(listType) is not IList created)
            {
                return false;
            }

            logs[worldStep] = created;
        }

        if (logs[worldStep] is not IList list)
        {
            return false;
        }

        list.Add(entry);
        Prune(logs, worldStep);
        return true;
    }

    /// <summary>按 DLC 规则清理超过保留步数的旧桶。</summary>
    private static void Prune(IDictionary logs, int worldStep)
    {
        List<object> stale = new();
        foreach (DictionaryEntry pair in logs)
        {
            if (pair.Key is int key && worldStep - key >= MaxLogAge)
            {
                stale.Add(key);
            }
        }

        foreach (object key in stale)
        {
            logs.Remove(key);
        }
    }

    private static bool Resolve()
    {
        if (resolved)
        {
            if (createEntryMethod is null && !warned)
            {
                warned = true;
                Plugin.DebugConsole.NewMessage(
                    "Outpost economy log unavailable: DLC types were not found (entries are not written).",
                    Color.Yellow);
            }

            return createEntryMethod is not null;
        }

        resolved = true;

        outpostDataType = FindType("PersistentOutpostData");
        if (outpostDataType is null && !warned)
        {
            warned = true;
            Plugin.DebugConsole.NewMessage(
                "[WorkShift] economy log: PersistentOutpostData not found.", Color.Yellow);
        }
        if (outpostDataType is null && !warned)
        {
            warned = true;
            Plugin.DebugConsole.NewMessage(
                "[WorkShift] economy log: PersistentOutpostData not found.", Color.Yellow);
        }
        if (outpostDataType is null)
        {
            return false;
        }

        getOutpostDataMethod = outpostDataType.GetMethod(
            "GetPersistentOutpostData", BindingFlags.Public | BindingFlags.Static);
        resourceManagerProperty = outpostDataType.GetProperty(
            "ResourceManager", BindingFlags.Public | BindingFlags.Instance);
        // Logs 是 public 字段（SortedDictionary<int, List<EconomyLogEntry>>），不是属性
        logsField = outpostDataType.GetField("Logs", BindingFlags.Public | BindingFlags.Instance)
            ?? outpostDataType.GetField("Logs", BindingFlags.NonPublic | BindingFlags.Instance);
        logsProperty = logsField is null
            ? outpostDataType.GetProperty("Logs", BindingFlags.Public | BindingFlags.Instance)
                ?? outpostDataType.GetProperty("Logs", BindingFlags.NonPublic | BindingFlags.Instance)
            : null;

        if (resourceManagerProperty?.PropertyType is { } managerType)
        {
            tryGetResourceMethod = managerType.GetMethod(
                "TryGetResource", BindingFlags.Public | BindingFlags.Instance);
        }

        Type? managementType = FindType("OutpostManagementUI");
        managementInstanceProperty = managementType?.GetProperty(
            "Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        overviewProperty = managementType?.GetProperty(
            "OutpostOverviewUI", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        overviewRefreshMethod = overviewProperty?.PropertyType.GetMethod(
            "Refresh", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        specialEntryType = FindType("EconomyLogEntrySpecial");
        createEntryMethod = specialEntryType?.GetMethod("Create", BindingFlags.Public | BindingFlags.Static);

        bool ok = createEntryMethod is not null && (logsField is not null || logsProperty is not null);
        if (!ok && !warned)
        {
            warned = true;
            Plugin.DebugConsole.NewMessage(
                $"[WorkShift] economy log disabled: entry={createEntryMethod is not null} logs={logsField is not null || logsProperty is not null}",
                Color.Yellow);
        }

        return ok;
    }

    private static Type? FindType(string name)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch
            {
                continue;
            }

            foreach (Type type in types)
            {
                if (type.Name == name)
                {
                    return type;
                }
            }
        }

        return null;
    }
}
