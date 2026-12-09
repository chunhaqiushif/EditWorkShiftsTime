namespace EditWorkShiftsTime;

/// <summary>本模组的自定义网络包头。</summary>
/// <remarks>
/// 包头用 <c>WriteRangedInteger</c> 按枚举取值范围编码（0~max 决定占用位数），
/// 因此保留一个高位哨兵值固定取值范围，后续新增消息类型不会改变已用位宽。
/// </remarks>
public enum WorkShiftNetHeader
{
    /// <summary>服务端 → 客户端：当前班次状态。</summary>
    State = 0,

    /// <summary>客户端 → 服务端：请求强制同步一次。</summary>
    SyncRequest = 1,

    /// <summary>客户端 → 服务端：直接推进一个工作班次并重新加载关卡。</summary>
    AdvanceShift = 2,

    /// <summary>客户端 → 服务端：接管当前停靠的哨站。</summary>
    TakeOverOutpost = 3,

    /// <summary>服务端 → 客户端：哨站接管、研究解锁、路径点连接与设置修改的处理结果。</summary>
    CommandResult = 4,

    /// <summary>客户端 → 服务端：立即完成当前研究。</summary>
    UnlockResearch = 5,

    /// <summary>客户端 → 服务端：按 ID 连接两个哨站路径点。</summary>
    LinkWaypoints = 6,

    /// <summary>客户端 → 服务端：请求修改巡回中锁定的设置。</summary>
    SettingChange = 7,

    /// <summary>取值范围哨兵，不注册任何处理函数。</summary>
    ReservedMax = 15,
}
