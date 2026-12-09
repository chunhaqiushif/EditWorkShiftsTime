using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;

namespace EditWorkShiftsTime;

/// <summary>服务端的钩子实现、广播与请求裁决。</summary>
internal static partial class PluginCore
{
    private static int lastBroadcastSteps = int.MinValue;
    private static int lastBroadcastRemaining = int.MinValue;
    private static int lastBroadcastMinutes = int.MinValue;

    private static partial Client? LocalClientPlatform() => null;

    private static partial bool CanSendToServerPlatform() => false;

    private static partial bool IsAuthorityPlatform() => true;

    private static partial bool TryRequestRemoteChangePlatform(bool lockDuringRound) => false;

    static partial void RegisterNetworkHandlers(IGameNetwork network, ISimpleHookService hooks)
    {
        hooks.RegisterHook<PluginGameModeUpdateDelegate>(OnGameModeUpdate);
        hooks.RegisterHook<PluginRoundStartedDelegate>(OnRoundStartedHook);
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftSyncRequest>(
            WorkShiftNetHeader.SyncRequest, OnSyncRequest);
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftSyncRequest>(
            WorkShiftNetHeader.AdvanceShift, OnAdvanceRequest);
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftSyncRequest>(
            WorkShiftNetHeader.TakeOverOutpost, OnTakeOverOutpostRequest);
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftSyncRequest>(
            WorkShiftNetHeader.UnlockResearch, OnUnlockResearchRequest);
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftWaypointLink>(
            WorkShiftNetHeader.LinkWaypoints, OnLinkWaypointsRequest);
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftSettingRequest>(
            WorkShiftNetHeader.SettingChange, OnSettingChangeRequest);
    }

    static partial void TickPlatform(float deltaTime) => Broadcast(force: false);

    static partial void OnRoundStartedPlatform()
    {
        lastBroadcastSteps = int.MinValue;
        lastBroadcastRemaining = int.MinValue;
        lastBroadcastMinutes = int.MinValue;
    }

    private static void OnRoundStartedHook(GameSession gameSession) => OnRoundStarted();

    /// <summary>状态发生变化时广播给所有已进入回合的客户端。</summary>
    private static void OnGameModeUpdate(GameMode mode, float deltaTime) => Tick(deltaTime);

    /// <summary>
    /// 关卡过渡内部只调用 GameSession.EndRound，服务器的 GameStarted 不会复位，
    /// 导致过渡末尾的 TryStartGame 返回 GameAlreadyStarted，玩家被留在结算状态并退回大厅。
    /// 这里在过渡结束后复核一次：仍未开新回合就复位标志并主动启动。
    /// </summary>
    static partial void EnsureRoundRestarted()
        => CoroutineManager.StartCoroutine(WaitAndRestartRound(), InstanceNames.RoundRestartCoroutine);

    private static IEnumerable<CoroutineStatus> WaitAndRestartRound()
    {
        yield return CoroutineStatus.Running;

        float waited = 0f;
        while (CoroutineManager.IsCoroutineRunning(InstanceNames.LevelTransitionCoroutine)
               && waited < Tuning.RoundRestartTimeout)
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
            server.GetType().GetProperty("GameStarted")
                ?.GetSetMethod(nonPublic: true)
                ?.Invoke(server, new object[] { false });
            object result = server.TryStartGame();
            Log($"Restarted the round ({result}).");
        }
        catch (Exception e)
        {
            LogError("Failed to restart the round: " + e.Message);
        }
    }

    /// <summary>处理客户端的手动同步请求，仅服务器主人有效。</summary>
    private static void OnSyncRequest(WorkShiftSyncRequest request, Client client)
    {
        try
        {
            if (!WorkShiftSettings.IsAllowedToChange(client))
            {
                LogError(WorkShiftText.Format("workshift.cmd.refused", ("[client]", client.Name)));
                return;
            }

            int sent = Broadcast(force: true);
            Log(WorkShiftText.Format(
                "workshift.cmd.forcesynced", ("[client]", client.Name), ("[clients]", sent.ToString())));
        }
        catch (Exception e)
        {
            LogError("Failed to handle sync request: " + e.Message);
        }
    }

    /// <summary>处理客户端的“下一工作班次”请求，权限与原版哨站建造一致。</summary>
    private static void OnAdvanceRequest(WorkShiftSyncRequest request, Client client)
    {
        try
        {
            if (!CampaignMode.AllowedToManageCampaign(client, ClientPermissions.ManageCampaign))
            {
                LogError(WorkShiftText.Format("workshift.cmd.nopermission", ("[client]", client.Name)));
                return;
            }

            if (!AdvanceOneWorkShift())
            {
                LogError("Failed to advance work shift: campaign or map unavailable.");
                return;
            }

            Log(WorkShiftText.Format("workshift.cmd.advanced", ("[client]", client.Name)));
        }
        catch (Exception e)
        {
            LogError("Failed to handle advance request: " + e.Message);
        }
    }

    /// <summary>处理客户端的哨站接管请求：需要作弊已启用且有哨站管理权限，结果回发给请求方。</summary>
    private static void OnTakeOverOutpostRequest(WorkShiftSyncRequest request, Client client)
    {
        try
        {
            int code = CheckCheatAndPermission(client);
            if (code == ResultCode.Ok)
            {
                code = !Level.IsLoadedOutpost ? ResultCode.NotDocked
                    : !TryTakeOver() ? ResultCode.Failed
                    : ResultCode.Ok;
            }

            SendResult(client, ResultKind.TakeOver, code);
        }
        catch (Exception e)
        {
            LogError("Failed to handle outpost takeover request: " + e.Message);
            SendResult(client, ResultKind.TakeOver, ResultCode.Failed);
        }
    }

    /// <summary>处理客户端的研究解锁请求：需要作弊已启用且有哨站管理权限，结果回发给请求方。</summary>
    private static void OnUnlockResearchRequest(WorkShiftSyncRequest request, Client client)
    {
        try
        {
            int code = CheckCheatAndPermission(client);
            if (code == ResultCode.Ok)
            {
                code = TryFinishCurrentResearch();
            }

            SendResult(client, ResultKind.UnlockResearch, code);
        }
        catch (Exception e)
        {
            LogError("Failed to handle research unlock request: " + e.Message);
            SendResult(client, ResultKind.UnlockResearch, ResultCode.Failed);
        }
    }

    /// <summary>处理客户端的路径点连接请求：需要作弊已启用且有哨站管理权限，结果回发给请求方。</summary>
    private static void OnLinkWaypointsRequest(WorkShiftWaypointLink request, Client client)
    {
        try
        {
            int code = CheckCheatAndPermission(client);
            if (code == ResultCode.Ok)
            {
                bool disconnect = (request.Flags & WaypointLinkFlags.Disconnect) != 0;
                bool retype = (request.Flags & WaypointLinkFlags.Retype) != 0;

                code = disconnect
                    ? OutpostWaypointLink.TryDisconnect(request.A, request.B, retype, Plugin.DebugConsole)
                    : retype
                        ? OutpostWaypointLink.TryRetype(
                            request.B > 0 ? new[] { request.A, request.B } : new[] { request.A }, Plugin.DebugConsole)
                        : OutpostWaypointLink.TryLink(request.A, request.B, Plugin.DebugConsole);
            }

            SendResult(client, ResultKind.WaypointLink, code);
        }
        catch (Exception e)
        {
            LogError("Failed to handle waypoint link request: " + e.Message);
            SendResult(client, ResultKind.WaypointLink, ResultCode.Failed);
        }
    }

    /// <summary>
    /// 把当前状态发给所有已进入回合的客户端；force 为 false 时只在状态变化时发送。
    /// </summary>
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

        if (!force
            && steps == lastBroadcastSteps
            && remainingSeconds == lastBroadcastRemaining
            && minutes == lastBroadcastMinutes)
        {
            return 0;
        }

        lastBroadcastSteps = steps;
        lastBroadcastRemaining = remainingSeconds;
        lastBroadcastMinutes = minutes;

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

    /// <summary>
    /// 处理设置修改请求：校验身份与巡回状态，通过后由服务端写入并按原版机制同步，
    /// 拒绝时把原因回发给请求方。
    /// </summary>
    private static void OnSettingChangeRequest(WorkShiftSettingRequest request, Client client)
    {
        try
        {
            int code = ResultCode.Ok;

            if (!WorkShiftSettings.IsAllowedToChange(client))
            {
                code = ResultCode.NoPermission;
            }
            else if (WorkShiftSettings.IsRoundRunning)
            {
                code = ResultCode.LockedDuringRound;
            }
            else
            {
                Plugin.Config?.ApplyLockedSettings(
                    request.FuelBilling != 0,
                    request.ResearchPerShift != 0,
                    request.CompensationPercent / 100f);
            }

            Plugin.GameNetwork.SendToClient(
                client, WorkShiftNetHeader.CommandResult, new WorkShiftResult(ResultKind.SettingChange, code));
        }
        catch (Exception e)
        {
            LogError("Failed to handle setting change request: " + e.Message);
        }
    }

    /// <summary>作弊与权限的统一校验：通过返回 <see cref="ResultCode.Ok"/>。</summary>
    private static int CheckCheatAndPermission(Client client)
    {
        if (!CheatsEnabled)
        {
            return ResultCode.NoCheats;
        }

        return CampaignMode.AllowedToManageCampaign(client, ClientPermissions.ManageCampaign)
            ? ResultCode.Ok
            : ResultCode.NoPermission;
    }

    /// <summary>把处理结果回发给请求方，并在失败时记一条日志。</summary>
    private static void SendResult(Client client, int kind, int code)
    {
        if (code != ResultCode.Ok)
        {
            LogError($"{client.Name}: {WorkShiftText.Get(ResultTextKey(kind, code))}");
        }

        Plugin.GameNetwork.SendToClient(client, WorkShiftNetHeader.CommandResult, new WorkShiftResult(kind, code));
    }
}
