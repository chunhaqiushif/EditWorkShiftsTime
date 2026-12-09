using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace EditWorkShiftsTime;

/// <summary>服务端控制台指令：直接执行并广播结果。</summary>
internal static partial class PluginCore
{
    /// <summary>服务端控制台：直接广播。</summary>
    static partial void ExecuteSync(IDebugConsole console)
    {
        int sent = Broadcast(force: true);

        if (sent < 0)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.nosync"), Color.Yellow);
            return;
        }

        console.NewMessage(
            WorkShiftText.Format("workshift.cmd.synced", ("[clients]", sent.ToString())), Color.Lime);
    }

    /// <summary>服务端控制台：直接接管当前停靠的哨站。</summary>
    static partial void ExecuteOwnOutpost(IDebugConsole console)
    {
        if (!Level.IsLoadedOutpost)
        {
            return;
        }

        if (!CheatsEnabled)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.ownnocheats"), Color.Yellow);
            return;
        }

        console.NewMessage(
            WorkShiftText.Get(TryTakeOver() ? "workshift.cmd.owndone" : "workshift.cmd.ownfailed"),
            Color.Lime);
    }

    /// <summary>服务端控制台：直接完成当前研究。</summary>
    static partial void ExecuteUnlockResearch(IDebugConsole console)
    {
        if (!CheatsEnabled)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.ownnocheats"), Color.Yellow);
            return;
        }

        int code = TryFinishCurrentResearch();
        console.NewMessage(
            WorkShiftText.Get(ResultTextKey(ResultKind.UnlockResearch, code)),
            code == 0 ? Color.Lime : Color.Yellow);
    }

    /// <summary>服务端控制台：按 ID 连接两个哨站路径点。</summary>
    static partial void ExecuteLinkWaypoint(IDebugConsole console, string[] args)
    {
        if (!CheatsEnabled)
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
}
