using Barotrauma;
using HarmonyLib;

namespace EditWorkShiftsTime;

/// <summary>回合初始出生：开关开启时，玩家与 NPC 船员都生成在潜艇内。</summary>
[HarmonyPatch(typeof(LevelData), nameof(LevelData.ShouldSpawnCrewInsideOutpost))]
internal static class CrewSpawnPatch
{
    private static bool Prefix(LevelData __instance, bool isInitialSpawn, ref bool __result)
    {
        if (!isInitialSpawn || Plugin.Config?.CrewSpawnsInSub != true)
        {
            return true;
        }

        if (__instance.StartOutpost is null || __instance.Type != LevelData.LevelType.Outpost)
        {
            return true;
        }

        __result = false;
        return false;
    }
}
