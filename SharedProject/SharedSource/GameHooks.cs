using Barotrauma;
using Barotrauma.Plugins;
using HarmonyLib;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>
/// Harmony 装配层：所有补丁统一从这里挂载，失败时分类记日志。
/// 回调本身负责用 try/catch 兜住异常，不让异常外泄到被补丁的方法。
/// </summary>
internal static partial class PluginCore
{
    /// <summary>补丁实例的固定标识，便于卸载时按标识彻底撤销。</summary>
    private const string HarmonyId = "EditWorkShiftsTime";

    private static Harmony? harmony;

    /// <summary>装配所有静态补丁（<c>[HarmonyPatch]</c> 标注的方法）。</summary>
    internal static void InstallStaticPatches()
    {
        Harmony instance = Harmony;
        try
        {
            instance.PatchAll(typeof(Plugin).Assembly);
        }
        catch (Exception e)
        {
            LogError("Failed to apply static patches: " + e.Message);
        }
    }

    /// <summary>装配全部补丁：静态补丁 + 需要运行时解析目标的补丁。</summary>
    internal static void InstallPatches(IHarmonyProvider provider)
    {
        harmony = provider.GetHarmony();
        InstallStaticPatches();
        PluginCore.InstallResearchPatch();
    }

    /// <summary>运行时补丁：给目标方法挂一个前缀或后缀。</summary>
    internal static void Patch(Type? targetType, string methodName, string callbackName, bool postfix = false)
    {
        if (targetType is null)
        {
            LogError($"Patch skipped: type not found for {methodName}.");
            return;
        }

        MethodInfo? target = FindPatchTarget(targetType, methodName);
        if (target is null)
        {
            LogError($"Patch skipped: method {targetType.Name}.{methodName} not found.");
            return;
        }

        MethodInfo? callback = typeof(PluginCore).Assembly
            .GetTypes()
            .Select(t => t.GetMethod(callbackName, BindingFlags.NonPublic | BindingFlags.Static))
            .FirstOrDefault(m => m is not null);

        if (callback is null)
        {
            LogError($"Patch skipped: callback {callbackName} not found.");
            return;
        }

        try
        {
            HarmonyMethod patch = new(callback);
            if (postfix)
            {
                Harmony.Patch(target, postfix: patch);
            }
            else
            {
                Harmony.Patch(target, prefix: patch);
            }
        }
        catch (Exception e)
        {
            LogError($"Failed to patch {targetType.Name}.{methodName}: {e.Message}");
        }
    }

    /// <summary>给已知方法挂补丁（目标方法已由调用方解析出来时使用）。</summary>
    internal static void Patch(MethodInfo? target, string callbackName, bool postfix = false)
    {
        if (target is null)
        {
            LogError($"Patch skipped: target for {callbackName} is null.");
            return;
        }

        MethodInfo? callback = typeof(PluginCore).Assembly
            .GetTypes()
            .Select(t => t.GetMethod(callbackName, BindingFlags.NonPublic | BindingFlags.Static))
            .FirstOrDefault(m => m is not null);

        if (callback is null)
        {
            LogError($"Patch skipped: callback {callbackName} not found.");
            return;
        }

        try
        {
            HarmonyMethod patch = new(callback);
            if (postfix)
            {
                Harmony.Patch(target, postfix: patch);
            }
            else
            {
                Harmony.Patch(target, prefix: patch);
            }
        }
        catch (Exception e)
        {
            LogError($"Failed to patch {target.DeclaringType?.Name}.{target.Name}: {e.Message}");
        }
    }

    private static MethodInfo? FindPatchTarget(Type targetType, string methodName)
    {
        try
        {
            return targetType.GetMethod(
                methodName,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
        }
        catch
        {
            return null;
        }
    }

    private static Harmony Harmony => harmony ??= new Harmony(HarmonyId);

    /// <summary>卸载时撤销全部补丁：包括提供者实例与可能单独创建的实例。</summary>
    internal static void UnpatchAll()
    {
        try
        {
            harmony?.UnpatchSelf();
        }
        catch (Exception e)
        {
            LogError("Failed to unpatch: " + e.Message);
        }

        harmony = null;

        try
        {
            new Harmony(HarmonyId).UnpatchSelf();
        }
        catch
        {
            // 同标识实例不存在时忽略
        }
    }
}
