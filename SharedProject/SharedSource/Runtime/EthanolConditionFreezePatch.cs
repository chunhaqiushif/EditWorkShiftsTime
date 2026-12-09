using Barotrauma;
using HarmonyLib;

namespace EditWorkShiftsTime;

/// <summary>冻结乙醇瓶的条件值下降，避免发电机持续消耗与界面数值闪烁。</summary>
[HarmonyPatch(typeof(Item), nameof(Item.Condition), MethodType.Setter)]
internal static class EthanolConditionFreezePatch
{
    private static bool Prefix(Item __instance, float value)
    {
        try
        {
            return !PluginCore.ShouldSuppressConditionWrite(__instance, value);
        }
        catch (Exception e)
        {
            PluginCore.LogError("Ethanol condition hook failed: " + e.Message);
            return true;
        }
    }
}
