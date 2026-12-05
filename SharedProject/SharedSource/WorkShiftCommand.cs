using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>控制台指令：手动同步班次状态、接管当前停靠的哨站。</summary>
internal static class WorkShiftCommand
{
    internal const string CommandName = "syncworkshifts|syncworkshift";

    internal const string OwnOutpostCommandName = "ownoutpost|takeoveroutpost";

    internal const string UnlockResearchCommandName = "unlockresearch|finishresearch";

    /// <summary>DebugConsole 类型在引用程序集里是 internal，只能反射读取。</summary>
    private static readonly FieldInfo? CheatsFlagField =
        typeof(IDebugConsole).Assembly.GetType("Barotrauma.DebugConsole")
            ?.GetField("CheatsEnabled", BindingFlags.Public | BindingFlags.Static);

    /// <summary>作弊是否已启用：服务端 enablecheats 只置 DebugConsole 的标志，端游还会置 CampaignMode。</summary>
    internal static bool CheatsEnabled =>
        CheatsFlagField?.GetValue(null) is true || GameMain.GameSession?.Campaign is { CheatsEnabled: true };

    internal static void Register(IDebugConsole console)
    {
        console.RegisterCommand(
            command: CommandName,
            helpMessage: "Force-sync the work shift state to all players. Server-side only; host permission required.",
            flags: CommandFlags.DoNotRelayToServer,
            onCommandExecuted: args => Execute(console));

        console.RegisterCommand(
            command: OwnOutpostCommandName,
            helpMessage: "Take over the outpost you are docked at. Requires cheats (enablecheats).",
            flags: CommandFlags.DoNotRelayToServer,
            onCommandExecuted: args => ExecuteOwnOutpost(console));

        console.RegisterCommand(
            command: UnlockResearchCommandName,
            helpMessage: "Instantly finish the research currently in progress. Requires cheats (enablecheats).",
            flags: CommandFlags.DoNotRelayToServer,
            onCommandExecuted: args => ExecuteUnlockResearch(console));
    }

#if SERVER
    /// <summary>服务端控制台：直接接管当前停靠的哨站。</summary>
    private static void ExecuteOwnOutpost(IDebugConsole console)
    {
        if (!Level.IsLoadedOutpost)
        {
            return;
        }

        if (!WorkShiftCommand.CheatsEnabled)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.ownnocheats"), Color.Yellow);
            return;
        }

        console.NewMessage(
            WorkShiftText.Get(OutpostTakeover.TryTakeOver()
                ? "workshift.cmd.owndone"
                : "workshift.cmd.ownfailed"),
            Color.Lime);
    }

    /// <summary>服务端控制台：直接完成当前研究。</summary>
    private static void ExecuteUnlockResearch(IDebugConsole console)
    {
        if (!WorkShiftCommand.CheatsEnabled)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.ownnocheats"), Color.Yellow);
            return;
        }

        int code = ResearchUnlock.TryFinishCurrentResearch();
        console.NewMessage(
            WorkShiftText.Get(WorkShiftSync.ResultTextKey(1, code)), code == 0 ? Color.Lime : Color.Yellow);
    }
#elif CLIENT
    /// <summary>客户端控制台：单机直接接管，联机交给服务端校验。</summary>
    private static void ExecuteOwnOutpost(IDebugConsole console)
    {
        if (!Level.IsLoadedOutpost)
        {
            return;
        }

        if (GameMain.Client != null)
        {
            Plugin.GameNetwork.Send(WorkShiftNetHeader.TakeOverOutpost, new WorkShiftSyncRequest(0));
            console.NewMessage(WorkShiftText.Get("workshift.cmd.ownrequested"), Color.Orange);
            return;
        }

        if (!WorkShiftCommand.CheatsEnabled)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.ownnocheats"), Color.Yellow);
            return;
        }

        console.NewMessage(
            WorkShiftText.Get(OutpostTakeover.TryTakeOver()
                ? "workshift.cmd.owndone"
                : "workshift.cmd.ownfailed"),
            Color.Lime);
    }

    /// <summary>客户端控制台：单机直接完成研究，联机交给服务端校验。</summary>
    private static void ExecuteUnlockResearch(IDebugConsole console)
    {
        if (GameMain.Client != null)
        {
            Plugin.GameNetwork.Send(WorkShiftNetHeader.UnlockResearch, new WorkShiftSyncRequest(0));
            console.NewMessage(WorkShiftText.Get("workshift.cmd.researchrequested"), Color.Orange);
            return;
        }

        if (!WorkShiftCommand.CheatsEnabled)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.ownnocheats"), Color.Yellow);
            return;
        }

        int code = ResearchUnlock.TryFinishCurrentResearch();
        console.NewMessage(
            WorkShiftText.Get(WorkShiftSync.ResultTextKey(1, code)), code == 0 ? Color.Lime : Color.Yellow);
    }
#endif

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
