using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework.Input;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>
/// 哨站管理界面开关：按键命中时走原版左上角按钮的同一条路径（<c>SetOpen(!isOpen)</c>）切换界面。
/// DLC 的 OutpostManagementUI 不可编译期引用，全部通过反射访问。
/// </summary>
internal static class OutpostManagementController
{
    /// <summary>DLC 类型解析失败后的重试间隔（秒）。</summary>
    private const float ResolveRetryInterval = 3f;

    /// <summary>左上角“管理哨站”按钮的 UserData，与 DLC 创建时一致。</summary>
    private const string ToggleButtonUserData = "OutpostManagementUI";

    /// <summary>两次切换之间的最短间隔（秒）。</summary>
    private const float ToggleCooldown = 0.2f;

    private static KeyOrMouse boundKey = new(Keys.F9);

    private static Type? uiType;
    private static FieldInfo? instanceField;
    private static FieldInfo? isOpenField;
    private static MethodInfo? toggleOpenMethod;

    private static float nextResolveAttempt;
    private static float nextToggleAllowed;

    /// <summary>当前已生效的按键，供设置界面显示。</summary>
    internal static KeyOrMouse BoundKey => boundKey;

    internal static void Install(ISimpleHookService hooks)
    {
        hooks.RegisterHook<PluginOnPreUpdateDelegate>(OnPreUpdate);
    }

    /// <summary>卸载时注销回调。</summary>
    internal static void Uninstall(ISimpleHookService hooks)
    {
        hooks.DeregisterHook<PluginOnPreUpdateDelegate>(OnPreUpdate);
    }

    internal static void Init(KeyOrMouse key) => boundKey = key;

    /// <summary>换绑按键。</summary>
    internal static void Rebind(KeyOrMouse key) => boundKey = key;

    /// <summary>每帧：跟随已生效的按键设置，并在按键命中时切换界面。</summary>
    private static void OnPreUpdate(float deltaTime)
    {
        try
        {
            OutpostKeySetting.SyncBinding();

            bool hit;
            try { hit = boundKey.IsHit(); }
            catch { hit = false; }

            if (!hit)
            {
                return;
            }

            float now = (float)Timing.TotalTimeUnpaused;
            if (now < nextToggleAllowed)
            {
                return;
            }

            nextToggleAllowed = now + ToggleCooldown;
            Toggle();
        }
        catch (Exception e)
        {
            PluginCore.LogError("Outpost management hotkey failed: " + e.Message);
        }
    }

    /// <summary>切换开/关；条件不满足时只记诊断日志。</summary>
    private static void Toggle()
    {
        if (!TryResolveUi() || instanceField?.GetValue(null) is not { } ui)
        {
            return;
        }

        // 判定只看左上角是否存在“管理哨站”按钮：按钮由 DLC 按可用条件创建
        if (!HasToggleButton() || GUI.KeyboardDispatcher?.Subscriber is not null)
        {
            return;
        }

        toggleOpenMethod?.Invoke(ui, null);
    }

    /// <summary>左上角是否已有“管理哨站”按钮；该按钮与界面实例由 DLC 同步维护。</summary>
    private static bool HasToggleButton()
        => GameMain.GameSession?.TopLeftButtonGroup?.GetChildByUserData(ToggleButtonUserData) is GUIButton;

    /// <summary>解析 DLC 界面类型；失败时按间隔重试，避免每帧遍历程序集。</summary>
    private static bool TryResolveUi()
    {
        if (instanceField is not null && toggleOpenMethod is not null)
        {
            return true;
        }

        float now = (float)Timing.TotalTimeUnpaused;
        if (now < nextResolveAttempt)
        {
            return false;
        }

        nextResolveAttempt = now + ResolveRetryInterval;

        uiType ??= PluginCore.FindTypeInAssemblies(PluginCore.TypeNames.OutpostManagementUI);
        if (uiType is null)
        {
            return false;
        }

        instanceField ??= uiType.GetField("Instance", BindingFlags.Public | BindingFlags.Static);
        isOpenField ??= uiType.GetField("isOpen", BindingFlags.Public | BindingFlags.Instance);
        toggleOpenMethod ??= uiType.GetMethod("ToggleOpen", BindingFlags.Public | BindingFlags.Instance);

        return instanceField is not null && toggleOpenMethod is not null;
    }
}
