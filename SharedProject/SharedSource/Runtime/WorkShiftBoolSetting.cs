using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;

namespace EditWorkShiftsTime;

/// <summary>值变动后触发回调的布尔设置项。</summary>
internal sealed class WorkShiftBoolSetting : BooleanSetting
{
    private readonly Action onChanged;

    internal WorkShiftBoolSetting(
        Identifier identifier, bool defaultValue, LocalizedString label, Action onChanged, bool lockDuringRound = false)
        : base(identifier, defaultValue, label)
    {
        this.onChanged = onChanged;
        LockDuringRound = lockDuringRound;
    }

    /// <summary>是否只在巡回开始前可改。</summary>
    internal bool LockDuringRound { get; }

    /// <summary>写入待应用值；由设置页的控件调用，点“应用”后才真正生效。</summary>
    internal void SetPending(bool value) => PendingValue = value;

    public override void Set(bool newValue)
    {
        if (newValue.Equals(Value))
        {
            return;
        }

        // 联机客户端：改为向服务端请求，由服务端裁决后按原版机制同步
        if (PluginCore.TryRequestRemoteChange(LockDuringRound))
        {
            PendingValue = newValue;
            return;
        }

        if (!PluginCore.AllowOrRevert(this))
        {
            return;
        }

        base.Set(newValue);
        onChanged();
    }

    /// <summary>
    /// 恢复默认只改待应用值，由“应用”提交；未获准修改（巡回中锁定 / 无权限）时跳过。
    /// 基类实现会直接写已生效值，导致不点“应用”也会生效。
    /// </summary>
    public override void ResetToDefault()
    {
        if (!PluginCore.AllowOrRevert(this))
        {
            return;
        }

        PendingValue = DefaultValue;
        PluginCore.NotifyPendingRestored();
    }

    public override void ReadMessage(IReadMessage readMessage)
    {
        base.ReadMessage(readMessage);
        onChanged();
    }
}
