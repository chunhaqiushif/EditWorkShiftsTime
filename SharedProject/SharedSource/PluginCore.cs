using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;

namespace EditWorkShiftsTime;

/// <summary>
/// 共享编排骨架：把「同一件事在两端做法不同」的部分收成 partial 方法，
/// 由 <c>PluginCore.Client.cs</c> / <c>PluginCore.Server.cs</c> 各自实现，共享层不感知端差异。
/// </summary>
internal static partial class PluginCore
{
    /// <summary>注册自定义网络包头与消息处理函数。</summary>
    internal static void RegisterNetwork(IGameNetwork network, ISimpleHookService hooks)
    {
        network.RegisterNetworkHeaders<WorkShiftNetHeader>();
        RegisterNetworkHandlers(network, hooks);
    }

    /// <summary>每帧驱动：班次派发器与哨站燃料结算。</summary>
    internal static void Tick(float deltaTime)
    {
        WorkShiftTicker.Tick(deltaTime);
        TickFuelBilling(deltaTime);
        TickOutpostCrewEnforcement(deltaTime);
        TickPlatform(deltaTime);
    }

    /// <summary>新回合开始：复位换算基准、结算锚点与快照。</summary>
    internal static void OnRoundStarted()
    {
        // DLC 可能在插件 Init 之后才加载：每次回合开始都补装一次拦截补丁
        InstallResearchPatch();

        WorkShiftExtraStepPatch.Clear();
        ClearSnapshot();
        Plugin.Config?.ResetRoundState();
        Plugin.Config?.EnforceMinMinutes();
        ResetFuelBillingState();
        ScheduleOutpostCrewEnforcement();
        OnRoundStartedPlatform();
    }

    /// <summary>卸载时注销全部每帧钩子，避免回调继续访问已卸载内容包的文本。</summary>
    internal static void DeregisterAllHooks()
    {
        if (Plugin.Hooks is { } hooks)
        {
            DeregisterNetworkHandlers(hooks);
        }
    }

    static partial void DeregisterNetworkHandlers(ISimpleHookService hooks);

    /// <summary>卸载时清空班次订阅。</summary>
    internal static void ClearTickerSubscribers() => WorkShiftTicker.ClearSubscribers();

    /// <summary>当前端是否是权威端（服务端、或单机时的本机）。</summary>
    internal static bool IsAuthority => IsAuthorityPlatform();

    /// <summary>
    /// 回合结束时把「按班次结算」的模块补齐到本次推进的步数。
    /// <para>
    /// 与 <see cref="SettleRound"/> 不同，这里**不做位置判定**：研究点归属战役全局，
    /// 与玩家身处自家哨站、他人哨站还是航道无关，只与过去了几个班次有关。
    /// </para>
    /// 仅在该开关开启时执行，关闭时行为与不装本模组一致。
    /// </summary>
    internal static void SettleShifts(int steps)
    {
        try
        {
            if (Plugin.Config?.ResearchBilledPerShift != true)
            {
                return;
            }

            WorkShiftTicker.SettleTo(steps);
        }
        catch (Exception e)
        {
            LogError("Work shift settlement failed: " + e.Message);
        }
    }

    // —— 各端实现 ——

    static partial void RegisterNetworkHandlers(IGameNetwork network, ISimpleHookService hooks);

    static partial void TickPlatform(float deltaTime);

    static partial void OnRoundStartedPlatform();

    // 返回非 void 的 partial 方法必须显式声明可访问性，未实现时返回 default
    private static partial bool IsAuthorityPlatform();
}
