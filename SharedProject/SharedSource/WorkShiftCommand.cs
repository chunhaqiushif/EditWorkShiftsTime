using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using System;
using System.Linq;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>控制台指令：同步班次状态、接管哨站、完成研究、连接哨站路径点。</summary>
internal static class WorkShiftCommand
{
    internal const string CommandName = "syncworkshifts";

    internal const string OwnOutpostCommandName = "ownthisoutpost";

    internal const string UnlockResearchCommandName = "finishoutpostresearchnow";

    internal const string LinkWaypointCommandName = "fixoutpostwaypoint";

    /// <summary>需要 enablecheats 才能执行的指令：本地直连 + 引擎级作弊校验。</summary>
    private const CommandFlags CheatCommandFlags = CommandFlags.DoNotRelayToServer | CommandFlags.IsCheat;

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
            flags: CheatCommandFlags,
            onCommandExecuted: args => ExecuteOwnOutpost(console));

        console.RegisterCommand(
            command: UnlockResearchCommandName,
            helpMessage: "Instantly finish the research currently in progress. Requires cheats (enablecheats).",
            flags: CheatCommandFlags,
            onCommandExecuted: args => ExecuteUnlockResearch(console));

        console.RegisterCommand(
            command: LinkWaypointCommandName,
            helpMessage: "Link or unlink outpost waypoints by ID and re-evaluate their type (door, ladder, passage, stairs). Requires cheats (enablecheats).",
            flags: CheatCommandFlags,
            onCommandExecuted: args => ExecuteLinkWaypoint(console, args));
    }

    /// <summary>解析参数：整数视为路径点 ID，其余识别为 disconnect / retype。</summary>
    private static bool TryParseArgs(string[] args, out List<int> ids, out bool disconnect, out bool retype)
    {
        ids = new List<int>();
        disconnect = false;
        retype = false;

        foreach (string arg in args)
        {
            if (int.TryParse(arg, out int id))
            {
                ids.Add(id);
            }
            else if (arg.Equals("disconnect", StringComparison.OrdinalIgnoreCase))
            {
                disconnect = true;
            }
            else if (arg.Equals("retype", StringComparison.OrdinalIgnoreCase))
            {
                retype = true;
            }
            else
            {
                return false;
            }
        }

        return ids.Count > 0;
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

    /// <summary>服务端控制台：按 ID 连接两个哨站路径点。</summary>
    private static void ExecuteLinkWaypoint(IDebugConsole console, string[] args)
    {
        if (!WorkShiftCommand.CheatsEnabled)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.ownnocheats"), Color.Yellow);
            return;
        }

        if (!TryParseArgs(args, out List<int> ids, out bool disconnect, out bool retype))
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.usage"), Color.Yellow);
            return;
        }

        if (retype && !disconnect)
        {
            OutpostWaypointLink.TryRetype(ids, console);
            return;
        }

        if (ids.Count != 2)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.twoonly"), Color.Yellow);
            return;
        }

        if (disconnect)
        {
            OutpostWaypointLink.TryDisconnect(ids[0], ids[1], retype, console);
            return;
        }

        OutpostWaypointLink.TryLink(ids[0], ids[1], console);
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

    /// <summary>客户端控制台：单机直接处理，联机交给服务端执行。</summary>
    private static void ExecuteLinkWaypoint(IDebugConsole console, string[] args)
    {
        if (!TryParseArgs(args, out List<int> ids, out bool disconnect, out bool retype))
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.usage"), Color.Yellow);
            return;
        }

        if (GameMain.Client != null)
        {
            if (retype && !disconnect)
            {
                // 重判支持任意多个点，联机时逐点请求
                foreach (int id in ids)
                {
                    Plugin.GameNetwork.Send(
                        WorkShiftNetHeader.LinkWaypoints, new WorkShiftWaypointLink(id, 0, 2));
                }

                console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.requested"), Color.Orange);
                return;
            }

            if (ids.Count != 2)
            {
                console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.twoonly"), Color.Yellow);
                return;
            }

            int flags = (disconnect ? 1 : 0) | (retype ? 2 : 0);
            Plugin.GameNetwork.Send(
                WorkShiftNetHeader.LinkWaypoints, new WorkShiftWaypointLink(ids[0], ids[1], flags));
            console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.requested"), Color.Orange);
            return;
        }

        if (!WorkShiftCommand.CheatsEnabled)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.ownnocheats"), Color.Yellow);
            return;
        }

        if (retype && !disconnect)
        {
            OutpostWaypointLink.TryRetype(ids, console);
            return;
        }

        if (ids.Count != 2)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.twoonly"), Color.Yellow);
            return;
        }

        if (disconnect)
        {
            OutpostWaypointLink.TryDisconnect(ids[0], ids[1], retype, console);
            return;
        }

        OutpostWaypointLink.TryLink(ids[0], ids[1], console);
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
