using Barotrauma;

namespace EditWorkShiftsTime;

/// <summary>服务端没有向自己发送消息的通道，此处仅作为编译占位。</summary>
internal static class WorkShiftSender
{
    internal static void Send<TData>(WorkShiftNetHeader header, TData data)
        where TData : INetSerializableStruct
    {
        // 服务端不会走到这里（CanSendToServer 恒为 false）
    }
}
