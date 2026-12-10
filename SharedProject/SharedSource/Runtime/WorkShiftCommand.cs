using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>控制台指令：同步班次状态、接管哨站、完成研究。</summary>
internal static partial class PluginCore
{
    /// <summary>需要 enablecheats 才能执行的指令：本地直连 + 引擎级作弊校验。</summary>
    private const CommandFlags CheatCommandFlags = CommandFlags.DoNotRelayToServer | CommandFlags.IsCheat;

    /// <summary>DebugConsole 类型在引用程序集里是 internal，只能反射读取。</summary>
    private static readonly FieldInfo? CheatsFlagField =
        typeof(IDebugConsole).Assembly.GetType("Barotrauma.DebugConsole")
            ?.GetField("CheatsEnabled", BindingFlags.Public | BindingFlags.Static);

    /// <summary>作弊是否已启用：服务端 enablecheats 只置 DebugConsole 的标志，端游还会置 CampaignMode。</summary>
    internal static bool CheatsEnabled =>
        CheatsFlagField?.GetValue(null) is true || GameMain.GameSession?.Campaign is { CheatsEnabled: true };

    internal static void RegisterCommands(IDebugConsole console)
    {
        console.RegisterCommand(
            command: Commands.Sync,
            helpMessage: "Force-sync the work shift state to all players. Server-side only; host permission required.",
            flags: CommandFlags.DoNotRelayToServer,
            onCommandExecuted: args => ExecuteSync(console));

        console.RegisterCommand(
            command: Commands.OwnOutpost,
            helpMessage: "Take over the outpost you are docked at. Requires cheats (enablecheats).",
            flags: CheatCommandFlags,
            onCommandExecuted: args => ExecuteOwnOutpost(console));

        console.RegisterCommand(
            command: Commands.UnlockResearch,
            helpMessage: "Instantly finish the research currently in progress. Requires cheats (enablecheats).",
            flags: CheatCommandFlags,
            onCommandExecuted: args => ExecuteUnlockResearch(console));
    }

    // —— 各端实现 ——

    static partial void ExecuteSync(IDebugConsole console);

    static partial void ExecuteOwnOutpost(IDebugConsole console);

    static partial void ExecuteUnlockResearch(IDebugConsole console);
}
