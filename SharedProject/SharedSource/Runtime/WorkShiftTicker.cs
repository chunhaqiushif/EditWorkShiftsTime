using Barotrauma;

namespace EditWorkShiftsTime;

/// <summary>
/// 唯一的班次派发器：以官方 CampaignMode.GetElapsedWorldSteps（已被本模组接管）为时钟，
/// 整班次序号增加 1 时通知订阅者；跳变或回退只重置锚点，不派发。
/// </summary>
internal static class WorkShiftTicker
{
    private static float timer;

    private static int lastFloor = -1;

    /// <summary>本回合已通过“下一工作班次”手动结算，等新回合再恢复自动派发。</summary>
    private static bool sealedThisRound;

    /// <summary>完成一个班次时触发，参数为完成的班次序号（1..上限）。</summary>
    internal static event Action<int>? ShiftCompleted;

    internal static void Tick(float deltaTime)
    {
        if (!PluginCore.IsAuthority || sealedThisRound)
        {
            return;
        }

        timer -= deltaTime;
        if (timer > 0f)
        {
            return;
        }

        timer = PluginCore.Tuning.TickerInterval;

        if (Plugin.Config is null || GameMain.GameSession is not { IsRunning: true } session)
        {
            lastFloor = -1;
            return;
        }

        int floor = (int)MathF.Floor(CampaignMode.GetElapsedWorldSteps(
            session.RoundDuration, CampaignMode.TransitionType.None));

        if (lastFloor < 0 || floor < lastFloor)
        {
            lastFloor = floor;
            return;
        }

        if (floor == lastFloor)
        {
            return;
        }

        int delta = floor - lastFloor;
        lastFloor = floor;

        // 只有“正好跨过一班”才结算；改时长等造成的跳变直接丢弃
        if (delta != 1)
        {
            return;
        }

        ShiftCompleted?.Invoke(floor);
    }

    internal static void Reset()
    {
        lastFloor = -1;
        timer = 0f;
        sealedThisRound = false;
    }

    /// <summary>
    /// 本回合已经结算过的班次数（0..上限），供界面显示累计消耗。
    /// 联机客户端本地不跑派发器，改用服务端广播的班次数。
    /// </summary>
    internal static int SettledShifts
    {
        get
        {
            if (PluginCore.IsSnapshotActive)
            {
                return Math.Max(0, PluginCore.ElapsedSteps);
            }

            return lastFloor < 0 ? 0 : lastFloor;
        }
    }

    /// <summary>
    /// 封盘并把已结算班次补齐到指定步数（供「下一工作班次」按钮使用）。
    /// 派发后直到本回合结束都不再自动派发，避免同一班次被重复结算。
    /// </summary>
    /// <returns>
    /// -1 = 非权威端，调用方不应推进回合；否则为本回合已结算的班次数。
    /// </returns>
    internal static int SealAndSettle(int targetSteps)
    {
        if (!PluginCore.IsAuthority)
        {
            return -1;
        }

        sealedThisRound = true;

        int target = Math.Clamp(targetSteps, 0, (int)PluginCore.Tuning.MaxWorldSteps);
        if (lastFloor < 0)
        {
            lastFloor = 0;
        }

        while (lastFloor < target)
        {
            lastFloor++;
            ShiftCompleted?.Invoke(lastFloor);
        }

        return lastFloor;
    }
}
