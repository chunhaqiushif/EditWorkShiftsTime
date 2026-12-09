using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;

namespace EditWorkShiftsTime;

/// <summary>值变动后触发回调的浮点设置项。</summary>
internal sealed class WorkShiftFloatSetting : FloatSetting
{
    private readonly Action onChanged;

    internal WorkShiftFloatSetting(
        Identifier identifier, float defaultValue, LocalizedString label, Action onChanged, bool lockDuringRound = false)
        : base(identifier, defaultValue, label)
    {
        this.onChanged = onChanged;
        LockDuringRound = lockDuringRound;
    }

    /// <summary>是否只在巡回开始前可改。</summary>
    internal bool LockDuringRound { get; }

    /// <summary>写入待应用值；由设置页的控件调用，点“应用”后才真正生效。</summary>
    internal void SetPending(float value) => PendingValue = value;

    public override void Set(float newValue)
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

    public override void ReadMessage(IReadMessage readMessage)
    {
        base.ReadMessage(readMessage);
        onChanged();
    }
}
