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

        int code = TryTakeOver();
        console.NewMessage(
            WorkShiftText.Get(ResultTextKey(ResultKind.TakeOver, code)),
            code == ResultCode.Ok ? Color.Lime : Color.Yellow);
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
}
