using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace EditWorkShiftsTime;

/// <summary>本模组的自定义网络包头。</summary>
/// <remarks>
/// 包头用 <c>WriteRangedInteger</c> 按枚举取值范围编码（0~max 决定占用位数），
/// 因此保留一个高位哨兵值固定取值范围，后续新增消息类型不会改变已用位宽。
/// </remarks>
internal enum WorkShiftNetHeader
{
    /// <summary>服务端 → 客户端：当前班次状态。</summary>
    State = 0,

    /// <summary>客户端 → 服务端：请求强制同步一次。</summary>
    SyncRequest = 1,

    /// <summary>客户端 → 服务端：直接推进一个工作班次并重新加载关卡。</summary>
    AdvanceShift = 2,

    /// <summary>取值范围哨兵，不注册任何处理函数。</summary>
    ReservedMax = 7,
}

/// <summary>服务端广播的当前班次状态。</summary>
[NetworkSerialize]
internal readonly record struct WorkShiftState(int ElapsedSteps, int RemainingSeconds, int ShiftMinutes) : INetSerializableStruct;

/// <summary>客户端发起的手动同步请求（无负载）。</summary>
[NetworkSerialize]
internal readonly record struct WorkShiftSyncRequest(int Reserved) : INetSerializableStruct;

/// <summary>客户端保存的服务端状态副本，联机时用它取代本地换算。</summary>
internal static class WorkShiftSnapshot
{
    internal static bool HasValue { get; private set; }

    /// <summary>已推进的整班次数。</summary>
    internal static int ElapsedSteps { get; private set; }

    /// <summary>当前班次剩余秒数。</summary>
    internal static int RemainingSeconds { get; private set; }

    /// <summary>本份状态对应的班次长度（分钟）。</summary>
    internal static int ShiftMinutes { get; private set; } = WorkShiftConfig.DefaultMinutes;

    /// <summary>是否需要采用服务端状态：有副本、当前是联机客户端、且回合进行中。</summary>
    internal static bool IsActive => HasValue
                                     && GameMain.NetworkMember is { IsClient: true }
                                     && GameMain.GameSession is { IsRunning: true };

    /// <summary>当前班次已走过的比例（0~1）。</summary>
    internal static float Fraction
    {
        get
        {
            float shiftSeconds = MathF.Max(1f, ShiftMinutes * 60f);
            return Math.Clamp(1f - RemainingSeconds / shiftSeconds, 0f, 1f);
        }
    }

    internal static void Set(in WorkShiftState state)
    {
        ElapsedSteps = state.ElapsedSteps;
        RemainingSeconds = state.RemainingSeconds;
        ShiftMinutes = state.ShiftMinutes;
        HasValue = true;
    }

    internal static void Clear() => HasValue = false;
}

/// <summary>班次状态的网络同步：服务端在数值变化时广播，客户端只读。</summary>
internal static class WorkShiftSync
{
    internal static void Register(IGameNetwork network, ISimpleHookService hooks)
    {
        network.RegisterNetworkHeaders<WorkShiftNetHeader>();

#if SERVER
        hooks.RegisterHook<PluginGameModeUpdateDelegate>(OnGameModeUpdate);
        hooks.RegisterHook<PluginRoundStartedDelegate>(OnRoundStarted);
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftSyncRequest>(WorkShiftNetHeader.SyncRequest, OnSyncRequest);
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftSyncRequest>(WorkShiftNetHeader.AdvanceShift, OnAdvanceRequest);
#elif CLIENT
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftState>(WorkShiftNetHeader.State, OnStateReceived);
        hooks.RegisterHook<PluginRoundStartedDelegate>(OnRoundStarted);
#endif
    }

    /// <summary>推进一个工作班次并重新加载当前关卡；仅在权威端调用。</summary>
    internal static bool AdvanceOneWorkShift()
    {
        CampaignMode? campaign = GameMain.GameSession?.Campaign;
        if (campaign?.Map is null)
        {
            return false;
        }

        campaign.Map.ProgressWorld(campaign, CampaignMode.TransitionType.None, 1);
        campaign.SaveAndReloadLevel();
        return true;
    }

#if CLIENT
    private static void OnStateReceived(WorkShiftState state) => WorkShiftSnapshot.Set(state);

    private static void OnRoundStarted(GameSession gameSession)
    {
        WorkShiftSnapshot.Clear();
        Plugin.Config?.ResetRoundState();
    }

    /// <summary>向服务端请求一次强制同步。</summary>
    internal static void RequestSync() => Plugin.GameNetwork.Send(WorkShiftNetHeader.SyncRequest, new WorkShiftSyncRequest(0));
#elif SERVER
    private static int lastSteps = int.MinValue;
    private static int lastRemaining = int.MinValue;
    private static int lastMinutes = int.MinValue;

    private static void OnRoundStarted(GameSession gameSession)
    {
        Plugin.Config?.ResetRoundState();
        lastSteps = int.MinValue;
        lastRemaining = int.MinValue;
        lastMinutes = int.MinValue;
    }

    /// <summary>状态发生变化时广播给所有已进入回合的客户端。</summary>
    private static void OnGameModeUpdate(GameMode mode, float deltaTime)
    {
        Broadcast(force: false);
    }

    /// <summary>处理客户端的手动同步请求，仅服务器主人有效。</summary>
    private static void OnSyncRequest(WorkShiftSyncRequest request, Client client)
    {
        if (!WorkShiftConfig.IsAllowedToChange(client))
        {
            Plugin.DebugConsole.NewMessage(
                WorkShiftText.Format("workshift.cmd.refused", ("[client]", client.Name)), Color.Red);
            return;
        }

        int sent = Broadcast(force: true);
        Plugin.DebugConsole.NewMessage(
            WorkShiftText.Format(
                "workshift.cmd.forcesynced", ("[client]", client.Name), ("[clients]", sent.ToString())),
            Color.Lime);
    }

    /// <summary>处理客户端的“下一工作班次”请求，权限与原版哨站建造一致。</summary>
    private static void OnAdvanceRequest(WorkShiftSyncRequest request, Client client)
    {
        if (!CampaignMode.AllowedToManageCampaign(client, ClientPermissions.ManageCampaign))
        {
            Plugin.DebugConsole.NewMessage(
                WorkShiftText.Format("workshift.cmd.nopermission", ("[client]", client.Name)), Color.Red);
            return;
        }

        if (!AdvanceOneWorkShift())
        {
            Plugin.DebugConsole.NewMessage("Failed to advance work shift: campaign or map unavailable.", Color.Red);
            return;
        }

        Plugin.DebugConsole.NewMessage(
            WorkShiftText.Format("workshift.cmd.advanced", ("[client]", client.Name)), Color.Lime);
    }

    /// <summary>把当前状态发给所有已进入回合的客户端；force 为 false 时只在状态变化时发送。</summary>
    /// <returns>发送的客户端数量；不在回合中时返回 -1。</returns>
    internal static int Broadcast(bool force)
    {
        if (Plugin.Config is null || GameMain.Server is null || GameMain.GameSession is not { IsRunning: true })
        {
            return -1;
        }

        float roundDuration = GameMain.GameSession.RoundDuration;
        int steps = (int)MathF.Floor(
            CampaignMode.GetElapsedWorldSteps(roundDuration, CampaignMode.TransitionType.None));
        int remainingSeconds = Plugin.Config.GetRemainingSeconds(roundDuration);
        int minutes = Plugin.Config.Minutes;

        if (!force && steps == lastSteps && remainingSeconds == lastRemaining && minutes == lastMinutes)
        {
            return 0;
        }

        lastSteps = steps;
        lastRemaining = remainingSeconds;
        lastMinutes = minutes;

        WorkShiftState state = new(steps, remainingSeconds, minutes);
        int sent = 0;
        foreach (Client client in GameMain.Server.ConnectedClients)
        {
            if (!client.InGame)
            {
                continue;
            }

            Plugin.GameNetwork.SendToClient(client, WorkShiftNetHeader.State, state);
            sent++;
        }

        return sent;
    }
#endif
}
