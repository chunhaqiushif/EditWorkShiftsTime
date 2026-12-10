using Barotrauma;
using Barotrauma.Plugins;
using System.Text;

namespace EditWorkShiftsTime;

/// <summary>
/// 哨站管理界面快捷键设置。服务端同样会保存设置文件，因此按键值另存一份自己的文件，
/// 避免任一端写盘时把该键覆盖掉；解析与运行时绑定在客户端完成。
/// </summary>
internal static partial class OutpostKeySetting
{
    private const string SettingIdentifier = "outpostmanagementkey";
    private const string DefaultKeyName = "F9";
    private const string StoreFileName = "outpostkey.txt";

    private static OutpostKeyBinding? setting;
    private static ISettingsService? service;
    private static string? storePath;

    internal static void Register(ISettingsService settings)
    {
        service = settings;
        storePath = ResolveStorePath(settings);

        setting = new OutpostKeyBinding(
            SettingIdentifier.ToIdentifier(), DefaultKeyName, "Outpost management key", OnApplied)
        {
            ShowInUI = false,
            SyncMode = SettingSyncMode.NoSync,
            ToolTip = "Press this key at your own outpost to open or close the outpost management UI.",
        };

        settings.RegisterSetting(setting);
    }

    /// <summary>当前已生效的按键名。</summary>
    internal static string Value => setting?.Value ?? DefaultKeyName;

    /// <summary>当前待应用的按键名。</summary>
    internal static string PendingValue => setting?.PendingValue ?? DefaultKeyName;

    /// <summary>写入待应用值，点“应用”时才真正生效。</summary>
    internal static void SetPending(string keyName)
    {
        setting?.SetPending(keyName);
        NotifyPendingChanged();
    }

    /// <summary>读取本模组自己的按键文件，覆盖设置文件里的旧值。</summary>
    internal static void LoadStored()
    {
        if (storePath is null)
        {
            return;
        }

        try
        {
            if (!System.IO.File.Exists(storePath))
            {
                return;
            }

            string raw = System.IO.File.ReadAllText(storePath, Encoding.UTF8).Trim();
            if (raw.Length > 0)
            {
                setting?.Set(raw);
            }
        }
        catch (Exception e)
        {
            PluginCore.LogError("Failed to read outpost key file: " + e.Message);
        }
    }

    /// <summary>应用后立即写盘：设置文件 + 本模组自己的按键文件。</summary>
    private static void OnApplied()
    {
        try
        {
            service?.Save();
        }
        catch (Exception e)
        {
            PluginCore.LogError("Failed to save outpost management key setting: " + e.Message);
        }

        WriteStore();
        NotifyBindingChanged();
    }

    private static void WriteStore()
    {
        if (storePath is null)
        {
            return;
        }

        try
        {
            System.IO.File.WriteAllText(storePath, Value, Encoding.UTF8);
        }
        catch (Exception e)
        {
            PluginCore.LogError("Failed to write outpost key file: " + e.Message);
        }
    }

    /// <summary>设置服务的存档目录；取不到时退化为不写独立文件。</summary>
    private static string? ResolveStorePath(ISettingsService settings)
    {
        try
        {
            if (settings.GetType().GetProperty("SaveFolder")?.GetValue(settings) is string folder
                && folder.Length > 0)
            {
                return System.IO.Path.Combine(folder, StoreFileName);
            }
        }
        catch (Exception e)
        {
            PluginCore.LogError("Failed to resolve settings folder: " + e.Message);
        }

        return null;
    }

    static partial void NotifyPendingChanged();

    static partial void NotifyBindingChanged();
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
