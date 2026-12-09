using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;

namespace EditWorkShiftsTime;

/// <summary>冻结反应堆的连续燃料消耗：由 <see cref="DockedFuelBilling"/> 决定是否归零。</summary>
[HarmonyPatch(typeof(ReactorBase), "GetCurrentFuelConsumption")]
internal static class ReactorFuelFreezePatch
{
    private static bool Prefix(ReactorBase __instance, ref float __result)
    {
        try
        {
            if (!PluginCore.ShouldFreeze(__instance.Item))
            {
                return true;
            }

            __result = 0f;
            return false;
        }
        catch (Exception e)
        {
            PluginCore.LogError("Reactor fuel hook failed: " + e.Message);
            return true;
        }
    }
}
