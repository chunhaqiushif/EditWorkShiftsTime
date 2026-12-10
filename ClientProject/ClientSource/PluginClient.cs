using Barotrauma;
using Barotrauma.Plugins;

namespace EditWorkShiftsTime;

public partial class Plugin
{
    public partial void InitProjectSpecific()
    {
        ISimpleHookService hooks = PluginServiceProvider.GetService<ISimpleHookService>();
        WorkShiftHud.Install(hooks);
        OutpostShiftButton.Install(hooks);
        OutpostShiftHud.Install(hooks);
        OutpostManagementController.Install(hooks);

        InitOutpostKey();
        PluginSettingsUI.Install(Config);
    }

    /// <summary>注册哨站管理快捷键（本地设置），加载后把绑定交给控制器。</summary>
    private static void InitOutpostKey()
    {
        if (Plugin.Config?.Service is not { } settings)
        {
            PluginCore.LogError("Settings service unavailable; outpost management hotkey disabled.");
            return;
        }

        OutpostKeySetting.Register(settings);

        // 设置项是在 Init 之后才注册的，需要重新加载一次才能读到文件里的旧值
        try { settings.Load(); }
        catch (Exception e) { PluginCore.LogError("Failed to load settings: " + e.Message); }

        OutpostKeySetting.AfterLoad();
        OutpostManagementController.Init(OutpostKeySetting.Resolve());
    }

    /// <summary>哨站管理界面的资源卡片要跟着工作班次显示，需在 DLC 界面类型可用后再挂补丁。</summary>
    public partial void OnContentLoadedPlatform() => OutpostResourceLabelPatch.Install();
}
