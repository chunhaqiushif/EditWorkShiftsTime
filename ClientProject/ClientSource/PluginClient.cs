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
        PluginSettingsUI.Install(Config);
    }
}