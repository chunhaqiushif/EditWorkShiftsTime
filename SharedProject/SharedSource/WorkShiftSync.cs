using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using System.Reflection;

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

    /// <summary>客户端 → 服务端：接管当前停靠的哨站。</summary>
    TakeOverOutpost = 3,

    /// <summary>服务端 → 客户端：哨站接管的处理结果。</summary>
    TakeOverResult = 4,

    /// <summary>客户端 → 服务端：立即完成当前研究。</summary>
    UnlockResearch = 5,

    /// <summary>客户端 → 服务端：按 ID 连接两个哨站路径点。</summary>
    LinkWaypoints = 6,

    /// <summary>取值范围哨兵，不注册任何处理函数。</summary>
    ReservedMax = 15,
}

/// <summary>服务端广播的当前班次状态。</summary>
[NetworkSerialize]
internal readonly record struct WorkShiftState(int ElapsedSteps, int RemainingSeconds, int ShiftMinutes) : INetSerializableStruct;

/// <summary>客户端发起的手动同步请求（无负载）。</summary>
[NetworkSerialize]
internal readonly record struct WorkShiftSyncRequest(int Reserved) : INetSerializableStruct;

/// <summary>指令处理结果：Kind 0 哨站接管、1 研究解锁；Code 0 成功、1 未启用作弊、2 无权限、3 未停靠、4 执行失败、5 无进行中的研究。</summary>
[NetworkSerialize]
internal readonly record struct WorkShiftResult(int Kind, int Code) : INetSerializableStruct;

/// <summary>按 ID 连接或断开两个路径点的请求；Flags 位 0 = 断开、位 1 = 重判类型。</summary>
[NetworkSerialize]
internal readonly record struct WorkShiftWaypointLink(int A, int B, int Flags) : INetSerializableStruct;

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
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftSyncRequest>(WorkShiftNetHeader.TakeOverOutpost, OnTakeOverOutpostRequest);
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftSyncRequest>(WorkShiftNetHeader.UnlockResearch, OnUnlockResearchRequest);
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftWaypointLink>(WorkShiftNetHeader.LinkWaypoints, OnLinkWaypointsRequest);
#elif CLIENT
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftState>(WorkShiftNetHeader.State, OnStateReceived);
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftResult>(WorkShiftNetHeader.TakeOverResult, OnCommandResult);
        hooks.RegisterHook<PluginRoundStartedDelegate>(OnRoundStarted);
#endif
    }

    /// <summary>结果代码对应的本地化文本键；kind 0 哨站接管、1 研究解锁、2 路径点连接。</summary>
    internal static string ResultTextKey(int kind, int code)
    {
        if (kind == 2)
        {
            return code switch
            {
                0 => "workshift.cmd.waypoint.result.done",
                1 => "workshift.cmd.waypoint.result.notfound",
                2 => "workshift.cmd.waypoint.result.notinoutpost",
                3 => "workshift.cmd.waypoint.result.samepoint",
                4 => "workshift.cmd.waypoint.result.blocked",
                5 => "workshift.cmd.waypoint.result.alreadylinked",
                6 => "workshift.cmd.waypoint.result.notlinked",
                7 => "workshift.cmd.waypoint.result.disconnected",
                8 => "workshift.cmd.waypoint.result.retyped",
                _ => "workshift.cmd.waypoint.result.failed",
            };
        }

        return code switch
        {
            0 => kind == 1 ? "workshift.cmd.researchdone" : "workshift.cmd.owndone",
            1 => "workshift.cmd.ownnocheats",
            2 => "workshift.cmd.ownnopermission",
            3 => "workshift.cmd.ownnotdocked",
            5 => "workshift.cmd.researchnone",
            _ => kind == 1 ? "workshift.cmd.researchfailed" : "workshift.cmd.ownfailed",
        };
    }

    /// <summary>推进一个工作班次并重新加载当前关卡；仅在权威端调用。</summary>
    internal static bool AdvanceOneWorkShift()
    {
        CampaignMode? campaign = GameMain.GameSession?.Campaign;
        if (campaign?.Map is null)
        {
            return false;
        }

        GameSession session = GameMain.GameSession!;
        float roundDuration = session.RoundDuration;
        int elapsed = (int)MathF.Floor(
            CampaignMode.GetElapsedWorldSteps(roundDuration, CampaignMode.TransitionType.None));

        // 未满班次时把回合时长补到下一个班次边界，让关卡过渡统一推进世界：
        // 过渡先结算任务、再推进世界，避免提前推进把当前地点的任务/事件状态改掉
        if (elapsed < CampaignMode.MaxWorldStepsPerRound)
        {
            float shiftSeconds = (Plugin.Config?.Minutes ?? WorkShiftConfig.DefaultMinutes) * 60f;
            if (!TrySetRoundDuration(session, roundDuration + shiftSeconds))
            {
                campaign.Map.ProgressWorld(campaign, CampaignMode.TransitionType.None, 1);
            }
        }

        campaign.SaveAndReloadLevel();
#if SERVER
        EnsureRoundRestarted();
#endif
        return true;
    }

#if SERVER
    /// <summary>
    /// 关卡过渡内部只调用 GameSession.EndRound，服务器的 GameStarted 不会复位，
    /// 导致过渡末尾的 TryStartGame 返回 GameAlreadyStarted，玩家被留在结算状态并退回大厅。
    /// 这里在过渡结束后复核一次：仍未开新回合就复位标志并主动启动。
    /// </summary>
    private static void EnsureRoundRestarted()
    {
        CoroutineManager.StartCoroutine(WaitAndRestartRound(), "WorkShift.RestartRound");
    }

    private static IEnumerable<CoroutineStatus> WaitAndRestartRound()
    {
        yield return CoroutineStatus.Running;

        float waited = 0f;
        while (CoroutineManager.IsCoroutineRunning("LevelTransition") && waited < 30f)
        {
            waited += CoroutineManager.DeltaTime;
            yield return CoroutineStatus.Running;
        }

        if (GameMain.Server is not { } server || !server.GameStarted)
        {
            yield break;
        }

        try
        {
            server.GetType().GetProperty("GameStarted")?.GetSetMethod(nonPublic: true)?.Invoke(server, new object[] { false });
            object result = server.TryStartGame();
            Plugin.DebugConsole.NewMessage($"Work shift: restarted the round ({result}).", Color.Lime);
        }
        catch (Exception e)
        {
            Plugin.DebugConsole.NewMessage("Work shift: failed to restart the round: " + e.Message, Color.Red);
        }
    }
#endif

    /// <summary>回合时长只有私有 setter，需反射写入；失败时调用方退回直接推进世界。</summary>
    private static bool TrySetRoundDuration(GameSession session, float value)
    {
        try
        {
            MethodInfo? setter = typeof(GameSession).GetProperty("RoundDuration")?.GetSetMethod(nonPublic: true);
            if (setter is null)
            {
                return false;
            }

            setter.Invoke(session, new object[] { value });
            return true;
        }
        catch (Exception e)
        {
            Plugin.DebugConsole.NewMessage("Failed to extend round duration: " + e.Message, Color.Red);
            return false;
        }
    }

#if CLIENT
    private static void OnStateReceived(WorkShiftState state) => WorkShiftSnapshot.Set(state);

    private static void OnRoundStarted(GameSession gameSession)
    {
        WorkShiftSnapshot.Clear();
        Plugin.Config?.ResetRoundState();
        Plugin.Config?.EnforceMinMinutes();
    }

    /// <summary>向服务端请求一次强制同步。</summary>
    internal static void RequestSync() => Plugin.GameNetwork.Send(WorkShiftNetHeader.SyncRequest, new WorkShiftSyncRequest(0));

    /// <summary>服务端回传的指令处理结果。</summary>
    private static void OnCommandResult(WorkShiftResult result)
    {
        Plugin.DebugConsole.NewMessage(
            WorkShiftText.Get(ResultTextKey(result.Kind, result.Code)), result.Code == 0 ? Color.Lime : Color.Red);
    }
#elif SERVER
    private static int lastSteps = int.MinValue;
    private static int lastRemaining = int.MinValue;
    private static int lastMinutes = int.MinValue;

    private static void OnRoundStarted(GameSession gameSession)
    {
        Plugin.Config?.ResetRoundState();
        Plugin.Config?.EnforceMinMinutes();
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

    /// <summary>处理客户端的哨站接管请求：需要作弊已启用且有哨站管理权限，结果回发给请求方。</summary>
    private static void OnTakeOverOutpostRequest(WorkShiftSyncRequest request, Client client)
    {
        int result = 0;

        if (!WorkShiftCommand.CheatsEnabled)
        {
            result = 1;
        }
        else if (!CampaignMode.AllowedToManageCampaign(client, ClientPermissions.ManageCampaign))
        {
            result = 2;
        }
        else if (!Level.IsLoadedOutpost)
        {
            result = 3;
        }
        else if (!OutpostTakeover.TryTakeOver())
        {
            result = 4;
        }

        if (result != 0)
        {
            Plugin.DebugConsole.NewMessage(
                $"{client.Name}: {WorkShiftText.Get(ResultTextKey(0, result))}", Color.Red);
        }

        Plugin.GameNetwork.SendToClient(client, WorkShiftNetHeader.TakeOverResult, new WorkShiftResult(0, result));
    }

    /// <summary>处理客户端的研究解锁请求：需要作弊已启用且有哨站管理权限，结果回发给请求方。</summary>
    private static void OnUnlockResearchRequest(WorkShiftSyncRequest request, Client client)
    {
        int result = 0;

        if (!WorkShiftCommand.CheatsEnabled)
        {
            result = 1;
        }
        else if (!CampaignMode.AllowedToManageCampaign(client, ClientPermissions.ManageCampaign))
        {
            result = 2;
        }
        else
        {
            result = ResearchUnlock.TryFinishCurrentResearch();
        }

        if (result != 0)
        {
            Plugin.DebugConsole.NewMessage(
                $"{client.Name}: {WorkShiftText.Get(ResultTextKey(1, result))}", Color.Red);
        }

        Plugin.GameNetwork.SendToClient(client, WorkShiftNetHeader.TakeOverResult, new WorkShiftResult(1, result));
    }

    /// <summary>处理客户端的路径点连接请求：需要作弊已启用且有哨站管理权限，结果回发给请求方。</summary>
    private static void OnLinkWaypointsRequest(WorkShiftWaypointLink request, Client client)
    {
        if (!WorkShiftCommand.CheatsEnabled
            || !CampaignMode.AllowedToManageCampaign(client, ClientPermissions.ManageCampaign))
        {
            Plugin.DebugConsole.NewMessage(
                $"{client.Name}: {WorkShiftText.Get("workshift.cmd.ownrefused")}", Color.Red);
            Plugin.GameNetwork.SendToClient(client, WorkShiftNetHeader.TakeOverResult, new WorkShiftResult(2, 2));
            return;
        }

        bool disconnect = (request.Flags & 1) != 0;
        bool retype = (request.Flags & 2) != 0;

        int result;
        if (disconnect)
        {
            result = OutpostWaypointLink.TryDisconnect(request.A, request.B, retype, Plugin.DebugConsole);
        }
        else if (retype)
        {
            result = OutpostWaypointLink.TryRetype(
                request.B > 0 ? new[] { request.A, request.B } : new[] { request.A }, Plugin.DebugConsole);
        }
        else
        {
            result = OutpostWaypointLink.TryLink(request.A, request.B, Plugin.DebugConsole);
        }

        Plugin.GameNetwork.SendToClient(client, WorkShiftNetHeader.TakeOverResult, new WorkShiftResult(2, result));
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
