using Barotrauma;

namespace EditWorkShiftsTime;

/// <summary>
/// 唯一的班次派发器：以官方 CampaignMode.GetElapsedWorldSteps（已被本模组接管）为时钟，
/// 整班次序号增加 1 时通知订阅者；跳变或回退只重置锚点，不派发。
/// </summary>
internal static class WorkShiftTicker
{
    /// <summary>检查间隔（秒）。</summary>
    private const float Interval = 0.25f;

    private static float timer;

    private static int lastFloor = -1;

#if SERVER
    private static bool IsAuthority => true;
#else
    private static bool IsAuthority => GameMain.Client == null;
#endif

    /// <summary>完成一个班次时触发，参数为完成的班次序号（1..5）。</summary>
    internal static event Action<int>? ShiftCompleted;

    internal static void Tick(float deltaTime)
    {
        if (!IsAuthority)
        {
            return;
        }

        timer -= deltaTime;
        if (timer > 0f)
        {
            return;
        }

        timer = Interval;

        if (Plugin.Config is null
            || GameMain.GameSession is not { IsRunning: true } session)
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
    }
}
