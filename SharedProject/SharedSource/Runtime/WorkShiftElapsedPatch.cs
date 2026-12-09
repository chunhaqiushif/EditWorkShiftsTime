using Barotrauma;
using HarmonyLib;

namespace EditWorkShiftsTime;

/// <summary>
/// 接管 <see cref="CampaignMode.GetElapsedWorldSteps"/>，把「10 分钟 = 1 个工作班次」换成设置里的时长。
/// 该方法为 const 驱动的静态换算，无法在运行时改常量，只能整体替换返回值。
/// </summary>
[HarmonyPatch(typeof(CampaignMode), nameof(CampaignMode.GetElapsedWorldSteps))]
internal static class WorkShiftElapsedPatch
{
    private static bool Prefix(float roundDuration, CampaignMode.TransitionType transitionType, ref float __result)
    {
        try
        {
            if (Plugin.Config is null)
            {
                return true;
            }

            __result = Plugin.Config.GetElapsedWorldSteps(roundDuration, transitionType);
            return false;
        }
        catch (Exception e)
        {
            PluginCore.LogError("Work shift duration override failed: " + e.Message);
            return true;
        }
    }
}
