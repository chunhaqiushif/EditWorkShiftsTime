using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;

namespace EditWorkShiftsTime;

public partial class Plugin : IBarotraumaPlugin
{
    public static readonly IDebugConsole DebugConsole = PluginServiceProvider.GetService<IDebugConsole>();

    /// <summary>工作班次设置：注册、同步、落盘、时长换算。</summary>
    internal static WorkShiftSettings Config { get; private set; } = null!;

    /// <summary>自定义网络消息服务，注册与发送共用同一个实例。</summary>
    internal static IGameNetwork GameNetwork { get; private set; } = null!;

    public void Init()
    {
        PluginCore.Log("Edit Work Shifts Duration loaded");

        Config = new WorkShiftSettings(PluginServiceProvider.GetService<ISettingsService>());
        Config.Register();

        GameNetwork = PluginServiceProvider.GetService<IGameNetwork>();
        ISimpleHookService hooks = PluginServiceProvider.GetService<ISimpleHookService>();

        PluginCore.RegisterNetwork(GameNetwork, hooks);
        PluginCore.RegisterResearchShift();
        PluginCore.RegisterCommands(DebugConsole);
        PluginCore.InstallPatches(PluginServiceProvider.GetService<IHarmonyProvider>());

        InitProjectSpecific();
    }

    public partial void InitProjectSpecific();

    /// <summary>自身内容（含文本文件）加载完成后打印一次当前班次时长。</summary>
    public void OnContentLoaded()
    {
        Config?.LogLoadedLength();
        PluginCore.InstallResearchPatch();
        OnContentLoadedPlatform();
    }

    public partial void OnContentLoadedPlatform();

    public void Dispose()
    {
        Config?.Dispose();
        PluginCore.LogError("Edit Work Shifts Duration unloaded");
    }
}
