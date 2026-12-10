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

    /// <summary>Harmony 提供者，卸载时释放以撤掉所有补丁。</summary>
    private static IHarmonyProvider? harmonyProvider;

    /// <summary>钩子服务，卸载时用于注销本插件注册的每帧回调。</summary>
    internal static ISimpleHookService? Hooks { get; private set; }

    public void Init()
    {
        VerifyLog.Init();
        PluginCore.Log("Edit Work Shifts Duration loaded");

        Config = new WorkShiftSettings(PluginServiceProvider.GetService<ISettingsService>());
        Config.Register();
        RegisterPlatformSettings();
        Config.Load();

        GameNetwork = PluginServiceProvider.GetService<IGameNetwork>();
        ISimpleHookService hooks = PluginServiceProvider.GetService<ISimpleHookService>();
        Hooks = hooks;

        // 补丁先于任何运行时 Patch 调用装配，避免生成第二个 Harmony 实例
        harmonyProvider = PluginServiceProvider.GetService<IHarmonyProvider>();
        PluginCore.InstallPatches(harmonyProvider);

        PluginCore.RegisterNetwork(GameNetwork, hooks);
        PluginCore.RegisterResearchShift();
        PluginCore.RegisterCommands(DebugConsole);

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
        PluginCore.Log("Edit Work Shifts Duration disposing");

        // 每一步单独兜异常：任何一步失败都不能中断后续清理
        Try(PluginCore.DeregisterAllHooks);
        Try(DisposePlatform);
        Try(PluginCore.ClearTickerSubscribers);
        Try(() => Config?.Dispose());

        // 补丁最后撤掉；撤不掉会让插件卸载后仍留在内存里
        Try(PluginCore.UnpatchAll);
        Try(() => (harmonyProvider as IDisposable)?.Dispose());
        harmonyProvider = null;

        PluginCore.Log("Edit Work Shifts Duration unloaded");
    }

    private static void Try(Action step)
    {
        try
        {
            step();
        }
        catch (Exception e)
        {
            PluginCore.LogError("Dispose step failed: " + e.Message);
        }
    }

    public partial void DisposePlatform();

    /// <summary>各端在设置加载前注册自己的设置项。</summary>
    public partial void RegisterPlatformSettings();

}
