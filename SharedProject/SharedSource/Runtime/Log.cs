using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace EditWorkShiftsTime;

/// <summary>本模组的日志出口：正常信息用 <see cref="Log"/>，异常与失败用 <see cref="LogError"/>。</summary>
internal static partial class PluginCore
{
    /// <summary>输出一条普通信息。</summary>
    internal static void Log(string message) => Console.NewMessage(message, Color.Lime);

    /// <summary>输出一条错误信息。</summary>
    internal static void LogError(string message) => Console.NewMessage(message, Color.Red);

    private static IDebugConsole Console => Plugin.DebugConsole;
}
