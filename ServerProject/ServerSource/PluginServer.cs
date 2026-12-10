using Barotrauma;
using Barotrauma.Plugins;

namespace EditWorkShiftsTime;

public partial class Plugin
{
    public partial void InitProjectSpecific()
    {
    }

    public partial void OnContentLoadedPlatform()
    {
    }

    public partial void RegisterPlatformSettings()
    {
    }

    public partial void DisposePlatform()
    {
        try
        {
            CoroutineManager.StopCoroutines(PluginCore.InstanceNames.RoundRestartCoroutine);
        }
        catch (Exception e)
        {
            PluginCore.LogError("Stop round restart coroutine failed: " + e.Message);
        }
    }
}
