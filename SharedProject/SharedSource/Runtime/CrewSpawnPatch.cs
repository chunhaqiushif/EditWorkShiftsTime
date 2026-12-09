using Barotrauma;
using HarmonyLib;

namespace EditWorkShiftsTime;

/// <summary>回合初始出生：开关开启时，玩家与 NPC 船员都生成在潜艇内。</summary>
[HarmonyPatch(typeof(Level), "ShouldSpawnCrewInsideOutpost")]
internal static class CrewSpawnPatch
{
    private static bool Prefix(bool isInitialSpawn, ref bool __result)
    {
        try
        {
            if (!isInitialSpawn
                || Plugin.Config?.CrewSpawnsInSub != true
                || !Level.IsLoadedOutpost
                || Submarine.MainSub is null)
            {
                return true;
            }

            __result = false;
            return false;
        }
        catch (Exception e)
        {
            PluginCore.LogError("Crew spawn hook failed: " + e.Message);
            return true;
        }
    }
}
