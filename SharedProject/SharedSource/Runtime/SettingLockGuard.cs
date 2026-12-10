using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;

namespace EditWorkShiftsTime;

/// <summary>设置被锁定的原因。</summary>
internal enum SettingLockKind
{
    /// <summary>可正常修改。</summary>
    None,

    /// <summary>巡回进行中，只能在开始前修改。</summary>
    Round,

    /// <summary>当前客户端没有修改权限。</summary>
    Permission,
}

/// <summary>设置项被锁定时的统一处理：回退待应用值，并在客户端给出提示。</summary>
internal static partial class PluginCore
{
    /// <summary>
    /// 判定当前端是否可以写入该设置；不允许时回退待应用值并提示，返回 false。
    /// </summary>
    internal static bool AllowOrRevert(ISetting setting)
    {
        if (setting.IsAllowedToSet(setting, LocalClient))
        {
            return true;
        }

        setting.Revert();
        NotifyLockedLocally(setting.IsAllowedToSet(setting, null) ? SettingLockKind.Round : SettingLockKind.Permission);
        return false;
    }

    /// <summary>当前端的操作者；服务端为 null（表示由服务端自身写入）。</summary>
    internal static Client? LocalClient => LocalClientPlatform();

    /// <summary>
    /// 待应用值被非控件来源改写（如原版“恢复默认”）后调用：
    /// 让设置页控件重新读出待应用值，避免显示与实际不一致。
    /// </summary>
    internal static void NotifyPendingRestored() => OnPendingRestored();

    private static partial Client? LocalClientPlatform();

    static partial void NotifyLockedLocally(SettingLockKind kind);

    static partial void OnPendingRestored();
}
