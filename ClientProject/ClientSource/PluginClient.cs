using Barotrauma;
using Barotrauma.Plugins;

namespace EditWorkShiftsTime;

public partial class Plugin
{
    public partial void InitProjectSpecific()
    {
        WorkShiftHud.Install(PluginServiceProvider.GetService<ISimpleHookService>());
    }
}