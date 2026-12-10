using Barotrauma;
using HarmonyLib;

namespace EditWorkShiftsTime;

/// <summary>
/// 出生位置接管：开启「船员生成在潜艇内」后，回合开始与死亡重生都改在潜艇内。
/// 入口是原版 <see cref="Level.ShouldSpawnCrewInsideOutpost"/>，返回 true 表示在哨站内出生。
/// </summary>
[HarmonyPatch(typeof(Level), "ShouldSpawnCrewInsideOutpost")]
internal static class CrewSpawnPatch
{
    private static bool Prefix(bool isInitialSpawn, ref bool __result)
    {
        try
        {
            if (Plugin.Config?.CrewSpawnsInSub != true
                || !Level.IsLoadedOutpost
                || Submarine.MainSub is null)
            {
                return true;
            }

            // 任务要求“在哨站内重生”时保留原版行为
            if (!isInitialSpawn && MissionForcesRespawnInOutpost())
            {
                VerifyLog.Write("[spawn] respawn kept at outpost: mission forces it");
                return true;
            }

            __result = false;
            VerifyLog.Write(
                $"[spawn] ShouldSpawnCrewInsideOutpost({(isInitialSpawn ? "initial" : "respawn")}) -> false");
            return false;
        }
        catch (Exception e)
        {
            PluginCore.LogError("Crew spawn hook failed: " + e.Message);
            return true;
        }
    }

    /// <summary>是否有任务强制玩家回到哨站内重生。</summary>
    private static bool MissionForcesRespawnInOutpost()
    {
        if (GameMain.GameSession?.Missions is not { } missions)
        {
            return false;
        }

        foreach (Mission mission in missions)
        {
            if (mission?.Prefab is { ForceRespawnInsideOutpost: true })
            {
                return true;
            }
        }

        return false;
    }
}
