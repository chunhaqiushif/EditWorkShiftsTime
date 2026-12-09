using Barotrauma;

namespace EditWorkShiftsTime;

/// <summary>服务端状态的本地副本；联机客户端用它取代本地换算。</summary>
internal static partial class PluginCore
{
    /// <summary>已推进的整班次数。</summary>
    internal static int ElapsedSteps { get; private set; }

    /// <summary>当前班次剩余秒数。</summary>
    internal static int RemainingSeconds { get; private set; }

    /// <summary>本份状态对应的班次长度（分钟）。</summary>
    internal static int ShiftMinutes { get; private set; } = Tuning.Shift.DefaultMinutes;

    /// <summary>是否收到过服务端下发的状态。</summary>
    internal static bool HasSnapshot { get; private set; }

    /// <summary>是否需要采用服务端状态：有副本、当前是联机客户端、且回合进行中。</summary>
    internal static bool IsSnapshotActive => HasSnapshot
                                             && GameMain.NetworkMember is { IsClient: true }
                                             && GameMain.GameSession is { IsRunning: true };

    /// <summary>当前班次已走过的比例（0~1）。</summary>
    internal static float ShiftFraction
    {
        get
        {
            float shiftSeconds = MathF.Max(1f, ShiftMinutes * 60f);
            return Math.Clamp(1f - RemainingSeconds / shiftSeconds, 0f, 1f);
        }
    }

    internal static void ApplySnapshot(in WorkShiftState state)
    {
        ElapsedSteps = state.ElapsedSteps;
        RemainingSeconds = state.RemainingSeconds;
        ShiftMinutes = state.ShiftMinutes;
        HasSnapshot = true;
    }

    internal static void ClearSnapshot() => HasSnapshot = false;
}
