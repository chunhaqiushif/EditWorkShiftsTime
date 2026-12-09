using Barotrauma;

namespace EditWorkShiftsTime;

/// <summary>服务端广播的当前班次状态。</summary>
[NetworkSerialize]
public readonly record struct WorkShiftState(int ElapsedSteps, int RemainingSeconds, int ShiftMinutes) : INetSerializableStruct;

/// <summary>客户端请求修改「巡回中锁定」的设置；浮点倍率按百分数编码。</summary>
[NetworkSerialize]
public readonly record struct WorkShiftSettingRequest(int FuelBilling, int ResearchPerShift, int CompensationPercent) : INetSerializableStruct;

/// <summary>客户端发起的手动同步请求（无负载）。</summary>
[NetworkSerialize]
public readonly record struct WorkShiftSyncRequest(int Reserved) : INetSerializableStruct;

/// <summary>
/// 指令处理结果。Kind 0 哨站接管、1 研究解锁、2 路径点连接、3 设置修改；
/// Code 0 成功、1 未启用作弊、2 无权限、3 未停靠、4 执行失败、5 无进行中的研究、6 巡回中锁定。
/// </summary>
[NetworkSerialize]
public readonly record struct WorkShiftResult(int Kind, int Code) : INetSerializableStruct;

/// <summary>按 ID 连接或断开两个路径点的请求；Flags 位 0 = 断开、位 1 = 重判类型。</summary>
[NetworkSerialize]
public readonly record struct WorkShiftWaypointLink(int A, int B, int Flags) : INetSerializableStruct;

/// <summary>路径点请求的 Flags 位含义。</summary>
internal static class WaypointLinkFlags
{
    /// <summary>断开而非连接。</summary>
    internal const int Disconnect = 1;

    /// <summary>重新判定路径点类型。</summary>
    internal const int Retype = 2;
}

/// <summary>指令处理结果的 Kind 取值。</summary>
internal static class ResultKind
{
    internal const int TakeOver = 0;
    internal const int UnlockResearch = 1;
    internal const int WaypointLink = 2;
    internal const int SettingChange = 3;
}

/// <summary>指令处理结果的 Code 取值。</summary>
internal static class ResultCode
{
    internal const int Ok = 0;
    internal const int NoCheats = 1;
    internal const int NoPermission = 2;
    internal const int NotDocked = 3;
    internal const int Failed = 4;
    internal const int NoResearch = 5;
    internal const int LockedDuringRound = 6;
}
