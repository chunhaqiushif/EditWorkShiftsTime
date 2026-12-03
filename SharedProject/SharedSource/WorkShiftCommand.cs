using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace EditWorkShiftsTime;

/// <summary>手动同步指令：把服务端当前的班次状态强制广播给所有玩家。</summary>
internal static class WorkShiftCommand
{
    internal const string CommandName = "syncworkshifts|syncworkshift";

    internal static void Register(IDebugConsole console)
    {
        console.RegisterCommand(
            command: CommandName,
            helpMessage: "Force-sync the work shift state to all players. Server-side only; host permission required.",
            flags: CommandFlags.DoNotRelayToServer,
            onCommandExecuted: args => Execute(console));
    }

#if SERVER
    /// <summary>服务端控制台：直接广播。</summary>
    private static void Execute(IDebugConsole console)
    {
        int sent = WorkShiftSync.Broadcast(force: true);

        if (sent < 0)
        {
            console.NewMessage("Not in a running round; nothing to sync.", Color.Yellow);
            return;
        }

        console.NewMessage($"Work shift state synced to {sent} client(s).", Color.Lime);
    }
#elif CLIENT
    /// <summary>客户端控制台：校验身份后请求服务端广播，单机无效。</summary>
    private static void Execute(IDebugConsole console)
    {
        if (GameMain.Client is null)
        {
            console.NewMessage("这条指令只在服务器会话中有效。", Color.Yellow);
            return;
        }

        if (!WorkShiftConfig.IsAllowedToChange(GameMain.Client.MyClient))
        {
            console.NewMessage("仅服务器主人可以使用该指令。", Color.Red);
            return;
        }

        WorkShiftSync.RequestSync();
        console.NewMessage("已请求服务端同步工作班次。", Color.Orange);
    }
#endif
}
