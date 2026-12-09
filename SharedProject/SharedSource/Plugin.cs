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
        DebugConsole.NewMessage("Edit Work Shifts Duration loaded", Color.Lime);

        Config = new WorkShiftConfig(PluginServiceProvider.GetService<ISettingsService>());
        Config.Register();

        GameNetwork = PluginServiceProvider.GetService<IGameNetwork>();
        WorkShiftSync.Register(GameNetwork, PluginServiceProvider.GetService<ISimpleHookService>());
        WorkShiftCommand.Register(DebugConsole);

        PluginServiceProvider.GetService<IHarmonyProvider>().PatchAll();

        InitProjectSpecific();
    }

    public partial void InitProjectSpecific();

    /// <summary>自身内容（含文本文件）加载完成后打印一次当前班次时长。</summary>
    public void OnContentLoaded()
    {
        Config?.LogLoadedLength();
        ResearchShift.TryPatch();
#if CLIENT
        // 哨站管理界面的资源卡片要跟着工作班次显示，需在 DLC 界面类型可用后再挂补丁
        OutpostResourceLabelPatch.Install();
#endif
    }

    public void Dispose()
    {
        Config?.Dispose();
        DebugConsole.NewMessage("Edit Work Shifts Duration unloaded", Color.Red);
    }
}
