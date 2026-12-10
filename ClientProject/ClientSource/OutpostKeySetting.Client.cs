using Barotrauma;
using Microsoft.Xna.Framework.Input;

namespace EditWorkShiftsTime;

/// <summary>客户端部分：把设置里的按键名解析为按键，并维护运行时绑定与界面显示。</summary>
internal static partial class OutpostKeySetting
{
    private static string? lastRaw;

    /// <summary>全部设置加载完成后调用，记录已生效的值。</summary>
    internal static void AfterLoad() => lastRaw = Value;

    /// <summary>设置值被外部改动（重置后应用、重新加载）时同步到运行时绑定。</summary>
    internal static void SyncBinding()
    {
        string raw = Value;
        if (raw == lastRaw)
        {
            return;
        }

        lastRaw = raw;
        OutpostManagementController.Rebind(Resolve());
        PluginSettingsUI.RefreshKeyButton();
    }

    /// <summary>解析已生效的按键，非法值回退到默认键。</summary>
    internal static KeyOrMouse Resolve() => Parse(Value);

    /// <summary>当前待应用值对应的按键名，用于设置界面。</summary>
    internal static string PendingKeyName => DisplayName(PendingValue);

    static partial void NotifyPendingChanged() => PluginSettingsUI.RefreshKeyButton();

    static partial void NotifyBindingChanged()
    {
        OutpostManagementController.Rebind(Resolve());
        PluginSettingsUI.RefreshKeyButton();
    }

    private static string DisplayName(string raw)
    {
        KeyOrMouse key = Parse(raw);
        try { return key.GetName().Value; }
        catch { return key.ToString(); }
    }

    private static KeyOrMouse Parse(string? raw)
    {
        if (TryParse(raw, out KeyOrMouse key))
        {
            return key;
        }

        if (!string.IsNullOrWhiteSpace(raw))
        {
            PluginCore.LogError($"Invalid outpost management key binding \"{raw}\", falling back to {DefaultKeyNameForLog}");
        }

        return new KeyOrMouse(Keys.F9);
    }

    private static bool TryParse(string? raw, out KeyOrMouse key)
    {
        key = new KeyOrMouse(Keys.F9);

        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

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

    private const string DefaultKeyNameForLog = "F9";
}
