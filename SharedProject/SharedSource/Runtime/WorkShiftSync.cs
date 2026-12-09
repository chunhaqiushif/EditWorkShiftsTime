using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace EditWorkShiftsTime;

/// <summary>班次状态的网络同步：服务端在数值变化时广播，客户端只读。</summary>
internal static partial class PluginCore
{
    /// <summary>
    /// 联机客户端且该项「巡回中锁定」时，把改动请求交给服务端裁决（服务端写入后按原版机制同步）。
    /// 单机、主机、未锁定项返回 false，由调用方本地写入。
    /// </summary>
    internal static bool TryRequestRemoteChange(bool lockDuringRound) => TryRequestRemoteChangePlatform(lockDuringRound);

    /// <summary>向服务端请求一次强制同步。</summary>
    internal static void RequestSync() => SendToServer(WorkShiftNetHeader.SyncRequest, new WorkShiftSyncRequest(0));

    /// <summary>请求推进一个工作班次。</summary>
    internal static void RequestAdvanceShift() => SendToServer(WorkShiftNetHeader.AdvanceShift, new WorkShiftSyncRequest(0));

    /// <summary>请求接管当前停靠的哨站。</summary>
    internal static void RequestTakeOverOutpost()
        => SendToServer(WorkShiftNetHeader.TakeOverOutpost, new WorkShiftSyncRequest(0));

    /// <summary>请求立即完成当前研究。</summary>
    internal static void RequestUnlockResearch()
        => SendToServer(WorkShiftNetHeader.UnlockResearch, new WorkShiftSyncRequest(0));

    /// <summary>请求连接或断开两个路径点。</summary>
    internal static void RequestWaypointLink(int a, int b, int flags)
        => SendToServer(WorkShiftNetHeader.LinkWaypoints, new WorkShiftWaypointLink(a, b, flags));

    /// <summary>把三个被锁定设置的待应用值发给服务端。</summary>
    internal static void RequestSettingChange(bool fuelBilling, bool researchPerShift, float compensation)
        => SendToServer(
            WorkShiftNetHeader.SettingChange,
            new WorkShiftSettingRequest(
                fuelBilling ? 1 : 0,
                researchPerShift ? 1 : 0,
                (int)MathF.Round(compensation * 100f)));

    /// <summary>客户端 → 服务端发送一条消息；服务端调用时无效果。</summary>
    internal static void SendToServer<TData>(WorkShiftNetHeader header, TData data)
        where TData : INetSerializableStruct
    {
        // IGameNetwork.Send 只存在于客户端程序集，服务端没有这个扩展方法
        if (!CanSendToServer)
        {
            return;
        }

        try
        {
            WorkShiftSender.Send(header, data);
        }
        catch (Exception e)
        {
            LogError("Failed to send work shift message: " + e.Message);
        }
    }

    /// <summary>结果代码对应的本地化文本键；kind 取值见 <see cref="ResultKind"/>。</summary>
    internal static string ResultTextKey(int kind, int code)
    {
        if (kind == ResultKind.WaypointLink)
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

        bool research = kind == ResultKind.UnlockResearch;
        return code switch
        {
            0 => research ? "workshift.cmd.researchdone" : "workshift.cmd.owndone",
            1 => "workshift.cmd.ownnocheats",
            2 => "workshift.cmd.ownnopermission",
            3 => "workshift.cmd.ownnotdocked",
            5 => "workshift.cmd.researchnone",
            _ => research ? "workshift.cmd.researchfailed" : "workshift.cmd.ownfailed",
        };
    }

    /// <summary>
    /// 推进一个工作班次：语义上等同于「按原版规则结束本回合」。
    /// 1) 先按 <see cref="WorkShiftSettings.GetRoundSteps"/> 算出推进步数（整班计数、零头舍去、最少 1 班）；
    /// 2) 把班次结算（研究点等订阅者）补齐到同一步数，保证与食物、燃料的口径一致；
    /// 3) 请求回合结束时的世界推进使用该步数；
    /// 4) 复用原版 <see cref="CampaignMode.SaveAndReloadLevel"/> 重新加载关卡。
    /// </summary>
    internal static bool AdvanceOneWorkShift()
    {
        CampaignMode? campaign = GameMain.GameSession?.Campaign;
        if (campaign?.Map is null)
        {
            return false;
        }

        // 过渡进行中再点会什么都不做，先拦下来，避免结算了却没推进世界
        if (CoroutineManager.IsCoroutineRunning(InstanceNames.LevelTransitionCoroutine))
        {
            return false;
        }

        int targetSteps = Plugin.Config?.GetRoundSteps(GameMain.GameSession?.RoundDuration ?? 0f) ?? -1;

        // -1 = 非权威端，交给服务端处理
        if (WorkShiftTicker.SealAndSettle(targetSteps) < 0)
        {
            return false;
        }

        WorkShiftExtraStepPatch.Request(targetSteps);

        campaign.SaveAndReloadLevel();
        EnsureRoundRestarted();
        return true;
    }

    // —— 各端实现 ——

    /// <summary>当前端能否向服务端发消息。</summary>
    private static bool CanSendToServer => CanSendToServerPlatform();

    private static partial bool CanSendToServerPlatform();

    private static partial bool TryRequestRemoteChangePlatform(bool lockDuringRound);

    /// <summary>关卡过渡结束后复核回合是否已重启（仅服务端需要）。</summary>
    static partial void EnsureRoundRestarted();
}
