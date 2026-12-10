using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework.Input;

namespace EditWorkShiftsTime;

/// <summary>
/// 哨站管理界面快捷键设置：负责存储、解析与生效，界面由 PluginSettingsUI 绘制。
/// 与其它设置一样走「待应用值 → 应用」流程；本地偏好，不参与联机同步。
/// </summary>
internal static class OutpostKeySetting
{
    private const string SettingIdentifier = "outpostmanagementkey";
    private const string DefaultKeyName = "F9";

    private static OutpostKeyBinding? setting;
    private static ISettingsService? service;
    private static string? lastRaw;

    internal static void Register(ISettingsService settings)
    {
        service = settings;
        setting = new OutpostKeyBinding(
            SettingIdentifier.ToIdentifier(), DefaultKeyName, "Outpost management key", OnApplied)
        {
            ShowInUI = false,
            SyncMode = SettingSyncMode.NoSync,
            ToolTip = "Press this key at your own outpost to open or close the outpost management UI.",
        };

        settings.RegisterSetting(setting);
    }

    /// <summary>全部设置 Load 完成后调用，记录已生效的值。</summary>
    internal static void AfterLoad()
    {
        lastRaw = setting?.Value;
    }

    /// <summary>设置值被外部改动（重置后应用、重新加载）时同步到运行时绑定。</summary>
    internal static void SyncBinding()
    {
        string? raw = setting?.Value;
        if (raw == lastRaw) return;

        lastRaw = raw;
        OutpostManagementController.Rebind(Resolve());
        PluginSettingsUI.RefreshKeyButton();
    }

    /// <summary>写入待应用值，点“应用”时才真正生效。</summary>
    internal static void SetPending(string keyName)
    {
        setting?.SetPending(keyName);
        PluginSettingsUI.RefreshKeyButton();
    }

    /// <summary>当前待应用值对应的按键名，用于设置界面。</summary>
    internal static string PendingKeyName => DisplayName(setting?.PendingValue);

    /// <summary>解析已生效的按键，非法值回退到默认键。</summary>
    internal static KeyOrMouse Resolve() => Parse(setting?.Value);

    private static string DisplayName(string? raw)
    {
        KeyOrMouse key = Parse(raw);
        try { return key.GetName().Value; }
        catch { return key.ToString(); }
    }

    private static KeyOrMouse Parse(string? raw)
    {
        if (TryParse(raw, out KeyOrMouse key)) return key;

        if (!string.IsNullOrWhiteSpace(raw))
        {
            PluginCore.LogError($"Invalid outpost management key binding \"{raw}\", falling back to {DefaultKeyName}");
        }

        return new KeyOrMouse(Keys.F9);
    }

    /// <summary>应用后立即换绑并落盘：游戏不会自动保存，不落盘时重开设置页会被文件里的旧值覆盖。</summary>
    private static void OnApplied()
    {
        OutpostManagementController.Rebind(Resolve());

        try { service?.Save(); }
        catch (Exception e) { PluginCore.LogError("Failed to save outpost management key setting: " + e.Message); }
    }

    private static bool TryParse(string? raw, out KeyOrMouse key)
    {
        key = new KeyOrMouse(Keys.F9);

        if (string.IsNullOrWhiteSpace(raw)) return false;

        string text = raw.Trim();

        if (Enum.TryParse(text, ignoreCase: true, out Keys parsedKey) && parsedKey != Keys.None)
        {
            key = new KeyOrMouse(parsedKey);
            return true;
        }

        if (Enum.TryParse(text, ignoreCase: true, out MouseButton parsedButton) && parsedButton != MouseButton.None)
        {
            key = new KeyOrMouse(parsedButton);
            return true;
        }

        return false;
    }
}

/// <summary>带待应用值的字符串设置：应用时触发回调，重置只改待应用值。</summary>
internal sealed class OutpostKeyBinding : StringSetting
{
    private readonly Action onApplied;

    internal OutpostKeyBinding(Identifier identifier, string defaultValue, LocalizedString label, Action onApplied)
        : base(identifier, defaultValue, label)
        => this.onApplied = onApplied;

    internal void SetPending(string value) => PendingValue = value;

    public override void Set(string newValue)
    {
        if (newValue.Equals(Value))
        {
            return;
        }

        base.Set(newValue);
        onApplied();
    }

    public override void ResetToDefault()
    {
        PendingValue = DefaultValue;
        PluginCore.NotifyPendingRestored();
    }
}
