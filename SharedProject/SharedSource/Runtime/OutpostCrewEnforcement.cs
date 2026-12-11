using Barotrauma;
using Microsoft.Xna.Framework;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>
/// 哨站成员严格生成在哨站：回合开始后执行一次，把己方哨站的居民放回哨站、恢复工作台指令并清除残留指令。
/// 依赖 Home &amp; Harbor DLC 的持久化哨站数据，全部通过反射访问。
/// </summary>
internal static partial class PluginCore
{
    /// <summary>延迟执行时间，等居民生成完毕再纠正。</summary>
    private const float EnforcementDelay = 3f;

    private static bool enforcementPending;
    private static float enforcementAt;
    private static bool loggedApiMissing;
    private static bool loggedWorkstationApiMissing;

    private static Type? dwellerManagerType;
    private static MethodInfo? getOutpostDataMethod;
    private static PropertyInfo? outpostIsOwnedProperty;
    private static FieldInfo? dwellerManagerField;
    private static MethodInfo? findDwellerMethod;
    private static MethodInfo? clearAIStateMethod;

    // 工作台恢复：居民信息成员取自 FindDwellerInfo 的返回类型，工作台类型取自同一程序集
    private static PropertyInfo? assignedWorkstationIdProperty;
    private static MethodInfo? findWorkstationMethod;
    private static MethodInfo? assignWorkstationMethod;
    private static MethodInfo? unassignWorkstationMethod;
    private static MethodInfo? hasCharacterAssignedMethod;
    private static PropertyInfo? workstationItemProperty;

    /// <summary>回合开始时登记一次延迟执行；只在权威端且选项开启时登记。</summary>
    internal static void ScheduleOutpostCrewEnforcement()
    {
        if (!IsAuthority || Plugin.Config?.StrictOutpostCrew != true)
        {
            return;
        }

        enforcementPending = true;
        enforcementAt = (float)Timing.TotalTimeUnpaused + EnforcementDelay;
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
        }
    }

    /// <summary>逐个检查居民：清指令、恢复工作台指令，必要时传送回哨站。</summary>
    private static void EnforceOutpostCrewSpawn()
    {
        if (!Level.IsLoadedOutpost
            || Level.Loaded?.StartLocation is not { } location
            || Level.Loaded.StartOutpost is not { } outpost)
        {
            return;
        }

        if (!TryResolveDwellerApi())
        {
            if (!loggedApiMissing)
            {
                loggedApiMissing = true;
                LogError("Outpost dweller API unavailable; strict outpost crew spawn skipped.");
            }

            return;
        }

        object? data = getOutpostDataMethod!.Invoke(null, new object[] { location });
        if (data is null || outpostIsOwnedProperty!.GetValue(data) is not true)
        {
            return;
        }

        object? manager = dwellerManagerField!.GetValue(data);
        if (manager is null)
        {
            return;
        }

        CrewManager? crew = GameMain.GameSession?.CrewManager;
        int spawnIndex = 0;

        foreach (Character character in Character.CharacterList)
        {
            if (character is null || character.IsDead || character.Removed)
            {
                continue;
            }

            object? dwellerInfo = Invoke(findDwellerMethod!, manager, character);
            if (dwellerInfo is null)
            {
                continue;
            }

            try
            {
                Invoke(clearAIStateMethod!, manager, character);
                character.Info?.SaveOrderData();

                // 已分配工作台的居民：ClearAIState 会连带删掉操作工作台的指令，
                // 这里按工作台重新下发，落点沿用原版"工作台舱室底部往上 110 像素"。
                if (TryRestoreWorkstation(character, dwellerInfo, out Vector2? workstationSpot))
                {
                    if (character.Submarine != outpost && workstationSpot is { } spot)
                    {
                        character.TeleportTo(spot);
                    }

                    continue;
                }

                if (character.Submarine != outpost
                    && TryGetSpawnPosition(crew, character, ref spawnIndex, out Vector2 position))
                {
                    character.TeleportTo(position);
                }
            }
            catch (Exception e)
            {
                LogError($"Failed to relocate outpost dweller {character.Name}: {e.Message}");
            }
        }
    }

    /// <summary>
    /// 按居民已分配的工作台重建"操作工作台"指令。
    /// 返回 true 表示该居民确实分配了工作台（是否取到落点由 <paramref name="spot"/> 是否为空决定）。
    /// </summary>
    private static bool TryRestoreWorkstation(Character character, object dwellerInfo, out Vector2? spot)
    {
        spot = null;

        if (!TryResolveWorkstationApi())
        {
            return false;
        }

        if (assignedWorkstationIdProperty!.GetValue(dwellerInfo) is not int workstationId || workstationId == 0)
        {
            return false;
        }

        if (findWorkstationMethod!.Invoke(null, new object[] { workstationId }) is not { } workstation)
        {
            return false;
        }

        // ClearAIState 只清了指令列表，assignedObjectives 里的条目仍在；
        // 直接 Assign 会因字典重复键抛异常，先解绑。
        if (hasCharacterAssignedMethod!.Invoke(workstation, new object[] { character }) is true)
        {
            unassignWorkstationMethod!.Invoke(workstation, new object[] { character });
        }

        assignWorkstationMethod!.Invoke(workstation, new object[] { character });

        if (workstationItemProperty!.GetValue(workstation) is Item item && item.CurrentHull is { } hull)
        {
            spot = new Vector2(item.WorldPosition.X, hull.WorldRect.Y - hull.WorldRect.Height + 110f);
        }

        return true;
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
        dwellerManagerType ??= FindTypeInAssemblies(TypeNames.OutpostDwellerManager);
        if (dataType is null || dwellerManagerType is null)
        {
            return false;
        }

        getOutpostDataMethod = dataType.GetMethod("GetPersistentOutpostData", Any);
        outpostIsOwnedProperty = dataType.GetProperty("IsPlayerOwned", Any);
        dwellerManagerField = dataType.GetField("DwellerManager", Any);
        findDwellerMethod = dwellerManagerType.GetMethod("FindDwellerInfo", Any);
        clearAIStateMethod = dwellerManagerType.GetMethod("ClearAIState", Any);

        return getOutpostDataMethod is not null
               && outpostIsOwnedProperty is not null
               && dwellerManagerField is not null
               && findDwellerMethod is not null
               && clearAIStateMethod is not null;
    }

    /// <summary>
    /// 解析工作台相关成员。工作台类型必须与居民管理器同程序集，
    /// 避免客户端 / 服务端两份同名 DLC 类型混用。
    /// </summary>
    private static bool TryResolveWorkstationApi()
    {
        if (assignWorkstationMethod is not null
            && unassignWorkstationMethod is not null
            && hasCharacterAssignedMethod is not null
            && findWorkstationMethod is not null
            && assignedWorkstationIdProperty is not null
            && workstationItemProperty is not null)
        {
            return true;
        }

        const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic
                                  | BindingFlags.Instance | BindingFlags.Static;

        if (dwellerManagerType is null || findDwellerMethod is null)
        {
            return false;
        }

        Type? workstationType = TypeFromAssembly(dwellerManagerType.Assembly, TypeNames.WorkstationComponent)
                                ?? FindTypeInAssemblies(TypeNames.WorkstationComponent);
        if (workstationType is null)
        {
            LogWorkstationApiMissing("workstation type not found");
            return false;
        }

        Type[] characterArg = { typeof(Character) };

        assignedWorkstationIdProperty ??= findDwellerMethod.ReturnType.GetProperty(
            "AssignedWorkstationId", Any);
        findWorkstationMethod ??= workstationType.GetMethod(
            "FindWorkstationWithID", Any, null, new[] { typeof(int) }, null);
        assignWorkstationMethod ??= workstationType.GetMethod(
            "AssignCharacter", Any, null, characterArg, null);
        unassignWorkstationMethod ??= workstationType.GetMethod(
            "UnassignCharacter", Any, null, characterArg, null);
        hasCharacterAssignedMethod ??= workstationType.GetMethod(
            "HasCharacterAssigned", Any, null, characterArg, null);
        workstationItemProperty ??= workstationType.GetProperty("Item", Any);

        bool resolved = assignedWorkstationIdProperty is not null
                        && findWorkstationMethod is not null
                        && assignWorkstationMethod is not null
                        && unassignWorkstationMethod is not null
                        && hasCharacterAssignedMethod is not null
                        && workstationItemProperty is not null;

        if (!resolved)
        {
            LogWorkstationApiMissing("member lookup incomplete");
        }

        return resolved;
    }

    /// <summary>工作台接口缺失只影响指令恢复，不阻断传送逻辑，因此单独记一次日志。</summary>
    private static void LogWorkstationApiMissing(string reason)
    {
        if (loggedWorkstationApiMissing)
        {
            return;
        }

        loggedWorkstationApiMissing = true;
        LogError($"Outpost workstation API unavailable ({reason}); workstation orders will not be restored.");
    }
}
