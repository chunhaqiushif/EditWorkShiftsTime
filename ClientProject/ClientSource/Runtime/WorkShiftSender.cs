using Barotrauma;
using Barotrauma.Networking;

namespace EditWorkShiftsTime;

/// <summary>客户端 → 服务端发送：<c>IGameNetwork.Send</c> 只存在于客户端程序集。</summary>
internal static class WorkShiftSender
{
    internal static void Send<TData>(WorkShiftNetHeader header, TData data)
        where TData : INetSerializableStruct
        => Plugin.GameNetwork.Send(header, data);
}
