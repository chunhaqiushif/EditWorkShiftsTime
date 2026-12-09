using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace EditWorkShiftsTime;

/// <summary>客户端控制台指令：单机直接执行，联机交给服务端校验。</summary>
internal static partial class PluginCore
{
    /// <summary>客户端控制台：校验身份后请求服务端广播，单机无效。</summary>
    static partial void ExecuteSync(IDebugConsole console)
    {
        if (GameMain.Client is null)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.serveronly"), Color.Yellow);
            return;
        }

        if (!WorkShiftSettings.IsAllowedToChange(GameMain.Client.MyClient))
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.notpermitted"), Color.Red);
            return;
        }

        RequestSync();
        console.NewMessage(WorkShiftText.Get("workshift.cmd.requested"), Color.Orange);
    }

    /// <summary>客户端控制台：单机直接接管，联机交给服务端校验。</summary>
    static partial void ExecuteOwnOutpost(IDebugConsole console)
    {
        if (!Level.IsLoadedOutpost)
        {
            return;
        }

        if (GameMain.Client != null)
        {
            RequestTakeOverOutpost();
            console.NewMessage(WorkShiftText.Get("workshift.cmd.ownrequested"), Color.Orange);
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

    /// <summary>客户端控制台：单机直接完成研究，联机交给服务端校验。</summary>
    static partial void ExecuteUnlockResearch(IDebugConsole console)
    {
        if (GameMain.Client != null)
        {
            RequestUnlockResearch();
            console.NewMessage(WorkShiftText.Get("workshift.cmd.researchrequested"), Color.Orange);
            return;
        }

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

    /// <summary>客户端控制台：单机直接处理，联机交给服务端执行。</summary>
    static partial void ExecuteLinkWaypoint(IDebugConsole console, string[] args)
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
                    RequestWaypointLink(id, 0, WaypointLinkFlags.Retype);
                }

                console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.requested"), Color.Orange);
                return;
            }

            if (ids.Count != 2)
            {
                console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.twoonly"), Color.Yellow);
                return;
            }

            int flags = (disconnect ? WaypointLinkFlags.Disconnect : 0) | (retype ? WaypointLinkFlags.Retype : 0);
            RequestWaypointLink(ids[0], ids[1], flags);
            console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.requested"), Color.Orange);
            return;
        }

        if (!CheatsEnabled)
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
}
