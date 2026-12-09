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
        PluginSettingsUI.Install(Config);
    }

    /// <summary>哨站管理界面的资源卡片要跟着工作班次显示，需在 DLC 界面类型可用后再挂补丁。</summary>
    public partial void OnContentLoadedPlatform() => OutpostResourceLabelPatch.Install();
}
