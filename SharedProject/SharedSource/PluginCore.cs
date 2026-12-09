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
        TickPlatform(deltaTime);
    }

    /// <summary>新回合开始：复位换算基准、结算锚点与快照。</summary>
    internal static void OnRoundStarted()
    {
        WorkShiftExtraStepPatch.Clear();
        ClearSnapshot();
        Plugin.Config?.ResetRoundState();
        Plugin.Config?.EnforceMinMinutes();
        ResetFuelBillingState();
        OnRoundStartedPlatform();
    }

    /// <summary>当前端是否是权威端（服务端、或单机时的本机）。</summary>
    internal static bool IsAuthority => IsAuthorityPlatform();

    // —— 各端实现 ——

    static partial void RegisterNetworkHandlers(IGameNetwork network, ISimpleHookService hooks);

    static partial void TickPlatform(float deltaTime);

    static partial void OnRoundStartedPlatform();

    // 返回非 void 的 partial 方法必须显式声明可访问性，未实现时返回 default
    private static partial bool IsAuthorityPlatform();
}
