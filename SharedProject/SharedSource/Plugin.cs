using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace EditWorkShiftsTime;

public partial class Plugin : IBarotraumaPlugin
{
    public static readonly IDebugConsole DebugConsole = PluginServiceProvider.GetService<IDebugConsole>();

    /// <summary>工作班次设置：注册、同步、落盘、时长换算。</summary>
    internal static WorkShiftConfig Config { get; private set; } = null!;

    /// <summary>自定义网络消息服务，注册与发送共用同一个实例。</summary>
    internal static IGameNetwork GameNetwork { get; private set; } = null!;

    public void Init()
    {
        DebugConsole.NewMessage("Edit Work Shifts Time loaded", Color.Lime);

        Config = new WorkShiftConfig(PluginServiceProvider.GetService<ISettingsService>());
        Config.Register();

        GameNetwork = PluginServiceProvider.GetService<IGameNetwork>();
        WorkShiftSync.Register(GameNetwork, PluginServiceProvider.GetService<ISimpleHookService>());
        WorkShiftCommand.Register(DebugConsole);

        PluginServiceProvider.GetService<IHarmonyProvider>().PatchAll();

        InitProjectSpecific();
    }

    public partial void InitProjectSpecific();

    public void OnContentLoaded()
    {
    }

    public void Dispose()
    {
        Config?.Dispose();
        DebugConsole.NewMessage("Edit Work Shifts Time unloaded", Color.Red);
    }
}
