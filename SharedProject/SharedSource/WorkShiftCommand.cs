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
            console.NewMessage(WorkShiftText.Get("workshift.cmd.nosync"), Color.Yellow);
            return;
        }

        console.NewMessage(
            WorkShiftText.Format("workshift.cmd.synced", ("[clients]", sent.ToString())), Color.Lime);
    }
#elif CLIENT
    /// <summary>客户端控制台：校验身份后请求服务端广播，单机无效。</summary>
    private static void Execute(IDebugConsole console)
    {
        if (GameMain.Client is null)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.serveronly"), Color.Yellow);
            return;
        }

        if (!WorkShiftConfig.IsAllowedToChange(GameMain.Client.MyClient))
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.notpermitted"), Color.Red);
            return;
        }

        WorkShiftSync.RequestSync();
        console.NewMessage(WorkShiftText.Get("workshift.cmd.requested"), Color.Orange);
    }
#endif
}
