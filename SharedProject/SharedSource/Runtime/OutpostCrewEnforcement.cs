using Barotrauma;
using Microsoft.Xna.Framework;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>
/// 哨站成员严格生成在哨站：回合开始后执行一次，把己方哨站的居民放回哨站出生点并清除残留指令。
/// 依赖 Home &amp; Harbor DLC 的持久化哨站数据，全部通过反射访问。
/// </summary>
internal static partial class PluginCore
{
    /// <summary>延迟执行时间，等居民生成完毕再纠正。</summary>
    private const float EnforcementDelay = 3f;

    private static bool enforcementPending;
    private static float enforcementAt;

    private static MethodInfo? getOutpostDataMethod;
    private static PropertyInfo? outpostIsOwnedProperty;
    private static FieldInfo? dwellerManagerField;
    private static MethodInfo? findDwellerMethod;
    private static MethodInfo? clearAIStateMethod;

    /// <summary>回合开始时登记一次延迟执行；只在权威端且选项开启时登记。</summary>
    internal static void ScheduleOutpostCrewEnforcement()
    {
        if (!IsAuthority)
        {
            return;
        }

        if (Plugin.Config?.StrictOutpostCrew != true)
        {
            VerifyLog.Write("[dweller] not scheduled: setting off");
            return;
        }

        enforcementPending = true;
        enforcementAt = (float)Timing.TotalTimeUnpaused + EnforcementDelay;
        VerifyLog.Write($"[dweller] scheduled in {EnforcementDelay:0.0}s");
    }

    /// <summary>到期后执行一次纠正。</summary>
    private static void TickOutpostCrewEnforcement(float deltaTime)
    {
        if (!enforcementPending || (float)Timing.TotalTimeUnpaused < enforcementAt)
        {
            return;
        }

        enforcementPending = false;

        try
        {
            EnforceOutpostCrewSpawn();
        }
        catch (Exception e)
        {
            LogError("Outpost crew enforcement failed: " + e.Message);
            VerifyLog.Write("[dweller] failed: " + e.Message);
        }
    }

    /// <summary>逐个检查居民：清指令、必要时传送到哨站出生点。</summary>
    private static void EnforceOutpostCrewSpawn()
    {
        if (!Level.IsLoadedOutpost
            || Level.Loaded?.StartLocation is not { } location
            || Level.Loaded.StartOutpost is not { } outpost)
        {
            VerifyLog.Write("[dweller] skipped: not at an outpost level");
            return;
        }

        if (!TryResolveDwellerApi())
        {
            VerifyLog.Write("[dweller] skipped: Home & Harbor dweller API not resolved");
            return;
        }

        object? data = getOutpostDataMethod!.Invoke(null, new object[] { location });
        if (data is null)
        {
            VerifyLog.Write("[dweller] skipped: no persistent outpost data");
            return;
        }

        if (outpostIsOwnedProperty!.GetValue(data) is not true)
        {
            VerifyLog.Write("[dweller] skipped: outpost is not owned by the player");
            return;
        }

        object? manager = dwellerManagerField!.GetValue(data);
        if (manager is null)
        {
            VerifyLog.Write("[dweller] skipped: dweller manager unavailable");
            return;
        }

        CrewManager? crew = GameMain.GameSession?.CrewManager;
        int spawnIndex = 0;
        int dwellers = 0;
        int moved = 0;

        foreach (Character character in Character.CharacterList)
        {
            if (character is null || character.IsDead || character.Removed)
            {
                continue;
            }

            if (Invoke(findDwellerMethod!, manager, character) is null)
            {
                continue;
            }

            dwellers++;
            string before = character.Submarine?.Info?.Name ?? "none";
            bool relocated = false;

            try
            {
                Invoke(clearAIStateMethod!, manager, character);

                try { character.Info?.SaveOrderData(); }
                catch (Exception e) { VerifyLog.Write($"[dweller] save orders failed for {character.Name}: {e.Message}"); }

                if (character.Submarine != outpost
                    && TryGetSpawnPosition(crew, character, ref spawnIndex, out Vector2 position))
                {
                    character.TeleportTo(position);
                    relocated = true;
                    moved++;
                }
            }
            catch (Exception e)
            {
                VerifyLog.Write($"[dweller] {character.Name} failed: {e.Message}");
                continue;
            }

            VerifyLog.Write(
                $"[dweller] {character.Name}: orders cleared, submarine {before} -> {character.Submarine?.Info?.Name ?? "none"}"
                + (relocated ? ", teleported" : string.Empty));
        }

        VerifyLog.Write($"[dweller] done: dwellers={dwellers} moved={moved}");
    }

    /// <summary>取一个哨站船员出生点；没有出生点时返回 false。</summary>
    private static bool TryGetSpawnPosition(
        CrewManager? crew, Character character, ref int index, out Vector2 position)
    {
        position = Vector2.Zero;
        if (crew is null)
        {
            return false;
        }

        List<WayPoint> points = crew.GetOutpostSpawnpoints(character.TeamID).ToList();
        if (points.Count == 0)
        {
            return false;
        }

        position = points[index % points.Count].WorldPosition;
        index++;
        return true;
    }

    /// <summary>调用反射方法：静态方法忽略实例参数。</summary>
    private static object? Invoke(MethodInfo method, object? target, params object?[] args)
        => method.Invoke(method.IsStatic ? null : target, args);

    /// <summary>解析并缓存 DLC 的居民接口；成员可见性与静态性均按实际声明匹配。</summary>
    private static bool TryResolveDwellerApi()
    {
        if (getOutpostDataMethod is not null
            && outpostIsOwnedProperty is not null
            && dwellerManagerField is not null
            && findDwellerMethod is not null
            && clearAIStateMethod is not null)
        {
            return true;
        }

        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic
                                  | BindingFlags.Instance | BindingFlags.Static;

        Type? dataType = FindTypeInAssemblies(TypeNames.PersistentOutpostData);
        Type? managerType = FindTypeInAssemblies(TypeNames.OutpostDwellerManager);
        if (dataType is null || managerType is null)
        {
            VerifyLog.Write($"[dweller] api missing: data={dataType is not null} manager={managerType is not null}");
            return false;
        }

        getOutpostDataMethod = dataType.GetMethod("GetPersistentOutpostData", Any);
        outpostIsOwnedProperty = dataType.GetProperty("IsPlayerOwned", Any);
        dwellerManagerField = dataType.GetField("DwellerManager", Any);
        findDwellerMethod = managerType.GetMethod("FindDwellerInfo", Any);
        clearAIStateMethod = managerType.GetMethod("ClearAIState", Any);

        VerifyLog.Write(
            $"[dweller] api: dataMethod={getOutpostDataMethod is not null}"
            + $" owned={outpostIsOwnedProperty is not null}"
            + $" managerField={dwellerManagerField is not null}"
            + $" find={findDwellerMethod is not null}(static={findDwellerMethod?.IsStatic})"
            + $" clear={clearAIStateMethod is not null}(static={clearAIStateMethod?.IsStatic})");

        return getOutpostDataMethod is not null
               && outpostIsOwnedProperty is not null
               && dwellerManagerField is not null
               && findDwellerMethod is not null
               && clearAIStateMethod is not null;
    }
}
