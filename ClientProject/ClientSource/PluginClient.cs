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
        OutpostResourceLabelPatch.InstallWithRetry(hooks);

        OutpostKeySetting.LoadStored();
        OutpostKeySetting.AfterLoad();
        OutpostManagementController.Init(OutpostKeySetting.Resolve());
        PluginSettingsUI.Install(Config);
    }

    /// <summary>哨站管理界面的资源卡片要跟着工作班次显示，需在 DLC 界面类型可用后再挂补丁。</summary>
    public partial void OnContentLoadedPlatform() => OutpostResourceLabelPatch.Install();

    /// <summary>卸载时撤掉注入到原版界面的控件，避免回调继续引用本插件。</summary>
    /// <summary>客户端设置项：哨站管理快捷键。</summary>
    public partial void RegisterPlatformSettings()
    {
        if (Plugin.Config?.Service is { } settings)
        {
            OutpostKeySetting.Register(settings);
        }
    }

    public partial void DisposePlatform()
    {
        try { OutpostShiftButton.RemoveInjected(); }
        catch (Exception e) { PluginCore.LogError("Remove outpost button failed: " + e.Message); }

        try { OutpostShiftHud.Remove(); }
        catch (Exception e) { PluginCore.LogError("Remove outpost HUD failed: " + e.Message); }

        try { PluginSettingsUI.Remove(); }
        catch (Exception e) { PluginCore.LogError("Remove settings UI failed: " + e.Message); }
    }
}
