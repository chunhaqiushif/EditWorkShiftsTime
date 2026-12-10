using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace EditWorkShiftsTime;

/// <summary>数值改动（本地写入或被服务端告知）后触发回调的整型设置项。</summary>
internal sealed class WorkShiftIntSetting : IntSetting
{
    private readonly Action onChanged;

    internal WorkShiftIntSetting(
        Identifier identifier, int defaultValue, LocalizedString label, Action onChanged)
        : base(identifier, defaultValue, label)
        => this.onChanged = onChanged;

    /// <summary>更新取值范围；自绘设置页每次打开都会读取该值。</summary>
    internal void ApplyRange(Point range) => Range = range;

    /// <summary>写入待应用值；由设置页的控件调用，点“应用”后才真正生效。</summary>
    internal void SetPending(int value) => PendingValue = value;

    /// <summary>本地校正取值（不经过权限判定、不触发同步）。</summary>
    internal void ClampLocally(int value)
    {
        Value = value;
        onChanged();
    }

    public override void Set(int newValue)
    {
        if (!PluginCore.AllowOrRevert(this))
        {
            return;
        }

        base.Set(newValue);
        onChanged();
    }

    /// <summary>
    /// 恢复默认只改待应用值，由“应用”提交；未获准修改时跳过。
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
