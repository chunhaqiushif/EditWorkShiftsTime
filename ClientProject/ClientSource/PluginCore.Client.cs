using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace EditWorkShiftsTime;

/// <summary>客户端的钩子实现与网络处理。</summary>
internal static partial class PluginCore
{
    /// <summary>同一时刻“应用”会连续写入多个设置，这里合并成一次请求。</summary>
    private static float lastLockedRequestTime = -1f;

    private static partial Client? LocalClientPlatform() => GameMain.Client?.MyClient;

    private static partial bool CanSendToServerPlatform() => GameMain.Client is not null;

    private static partial bool IsAuthorityPlatform() => GameMain.Client is null;

    static partial void NotifyLockedLocally(SettingLockKind kind) => PluginSettingsUI.OnLockedLocally(kind);

    static partial void OnPendingRestored() => PluginSettingsUI.RefreshFromPending();

    private static partial bool TryRequestRemoteChangePlatform(bool lockDuringRound)
    {
        if (!lockDuringRound || GameMain.NetworkMember is not { IsClient: true })
        {
            return false;
        }

        SendLockedChangeRequest();
        return true;
    }

    static partial void RegisterNetworkHandlers(IGameNetwork network, ISimpleHookService hooks)
    {
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftState>(WorkShiftNetHeader.State, OnStateReceived);
        network.RegisterHandler<WorkShiftNetHeader, WorkShiftResult>(WorkShiftNetHeader.CommandResult, OnCommandResult);
        hooks.RegisterHook<PluginRoundStartedDelegate>(OnRoundStartedHook);
        hooks.RegisterHook<PluginGameModeUpdateDelegate>(OnGameModeUpdate);
    }

    static partial void DeregisterNetworkHandlers(ISimpleHookService hooks)
    {
        hooks.DeregisterHook<PluginRoundStartedDelegate>(OnRoundStartedHook);
        hooks.DeregisterHook<PluginGameModeUpdateDelegate>(OnGameModeUpdate);

        WorkShiftHud.Uninstall(hooks);
        OutpostShiftButton.Uninstall(hooks);
        OutpostShiftHud.Uninstall(hooks);
        OutpostManagementController.Uninstall(hooks);
    }

    static partial void TickPlatform(float deltaTime) { }

    static partial void OnRoundStartedPlatform() { }

    /// <summary>每帧驱动：单机/主机负责燃料结算，纯客户端自动跳过。</summary>
    private static void OnGameModeUpdate(GameMode mode, float deltaTime) => Tick(deltaTime);

    private static void OnRoundStartedHook(GameSession gameSession) => OnRoundStarted();

    /// <summary>收到服务端状态；班次数前进时顺带刷新哨站管理界面的资源卡片。</summary>
    private static void OnStateReceived(WorkShiftState state)
    {
        try
        {
            bool advanced = !HasSnapshot || state.ElapsedSteps > ElapsedSteps;
            ApplySnapshot(state);

            if (advanced)
            {
                OutpostResourceLabelPatch.RefreshNow();
            }
        }
        catch (Exception e)
        {
            LogError("Failed to read work shift state: " + e.Message);
        }
    }

    /// <summary>把两个被锁定设置的待应用值发给服务端。</summary>
    private static void SendLockedChangeRequest()
    {
        float now = (float)Timing.TotalTimeUnpaused;
        if (MathF.Abs(now - lastLockedRequestTime) < Tuning.SettingRequestCoalesceWindow)
        {
            return;
        }

        lastLockedRequestTime = now;

        if (Plugin.Config is not { } config)
        {
            return;
        }

        RequestSettingChange(config.BillingPending, config.ResearchPending);
    }

    /// <summary>服务端回传的指令处理结果。</summary>
    private static void OnCommandResult(WorkShiftResult result)
    {
        try
        {
            // 设置修改请求：失败时回退选项、弹提示并拉取一次权威设置
            if (result.Kind == ResultKind.SettingChange)
            {
                if (result.Code != ResultCode.Ok)
                {
                    PluginSettingsUI.OnSettingsRejected(result.Code);
                }

                return;
            }

            string text = WorkShiftText.Get(ResultTextKey(result.Kind, result.Code));
            if (result.Code == ResultCode.Ok)
            {
                Log(text);
            }
            else
            {
                LogError(text);
            }
        }
        catch (Exception e)
        {
            LogError("Failed to handle command result: " + e.Message);
        }
    }
}
