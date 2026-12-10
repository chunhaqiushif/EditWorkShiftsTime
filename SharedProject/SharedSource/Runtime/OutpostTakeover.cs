using Barotrauma;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>把当前停靠的哨站转为玩家所有；DLC 的 PersistentOutpostData 不可编译期引用，故用反射调用。</summary>
internal static partial class PluginCore
{
    private static Type? takeoverDataType;
    private static MethodInfo? takeoverGetDataMethod;
    private static MethodInfo? takeoverSetOwnedMethod;
    private static PropertyInfo? takeoverIsOwnedProperty;
    private static PropertyInfo? takeoverIsFallbackProperty;

    /// <summary>当前停靠的哨站是否已归玩家所有。</summary>
    internal static bool IsCurrentOutpostOwned()
    {
        try
        {
            if (!Level.IsLoadedOutpost
                || Level.Loaded?.StartLocation is not { } location
                || !TryResolveOutpostType())
            {
                return false;
            }

            object? data = takeoverGetDataMethod?.Invoke(null, new object[] { location });
            return data is not null && takeoverIsOwnedProperty?.GetValue(data) is true;
        }
        catch (Exception e)
        {
            LogError("Own outpost check failed: " + e.Message);
            return false;
        }
    }

    /// <summary>
    /// 取得哨站管理权限。返回 <see cref="ResultCode"/> 取值：
    /// 0 成功、3 未停靠哨站、7 该哨站不可变更归属、4 DLC 不可用或执行失败。
    /// </summary>
    internal static int TryTakeOver()
    {
        try
        {
            if (!Level.IsLoadedOutpost
                || Level.Loaded?.StartLocation is not { } location
                || !TryResolveOutpostType())
            {
                return ResultCode.NotDocked;
            }

            object? data = takeoverGetDataMethod!.Invoke(null, new object[] { location });
            if (data is null)
            {
                return ResultCode.Failed;
            }

            // 1.29.3 起原版把「预生成的 fallback 哨站」排除在可变更归属之外
            // （PersistentOutpostData.AllowChangingOwnership）。这里用 force 强推会绕过那条修复，
            // 所以先自行拦下；老版本没有该属性时属性为 null，行为不变。
            if (takeoverIsFallbackProperty?.GetValue(data) is true)
            {
                Log("Outpost takeover refused: the loaded outpost is a generated fallback outpost.");
                return ResultCode.NotClaimable;
            }

            // SetPlayerOwned(bool isPlayerOwned, bool force, bool createMessageBox, bool createNetworkEvent)
            takeoverSetOwnedMethod!.Invoke(data, new object[] { true, true, false, true });
            return ResultCode.Ok;
        }
        catch (Exception e)
        {
            LogError("Outpost takeover failed: " + e.Message);
            return ResultCode.Failed;
        }
    }

    private static bool TryResolveOutpostType()
    {
        if (takeoverDataType is not null)
        {
            return true;
        }

        if (FindTypeInAssemblies(TypeNames.PersistentOutpostData) is not { } found)
        {
            return false;
        }

        takeoverDataType = found;
        takeoverGetDataMethod = found.GetMethod(
            "GetPersistentOutpostData", BindingFlags.Public | BindingFlags.Static,
            null, new[] { typeof(Location) }, null);
        takeoverSetOwnedMethod = found.GetMethod("SetPlayerOwned", BindingFlags.Public | BindingFlags.Instance);
        takeoverIsOwnedProperty = found.GetProperty("IsPlayerOwned", BindingFlags.Public | BindingFlags.Instance);

        // 1.29.3 新增；缺失时保持 null，表示不做该判定
        takeoverIsFallbackProperty = found.GetProperty(
            "IsLoadedAsFallbackOutpost", BindingFlags.Public | BindingFlags.Instance);

        return takeoverGetDataMethod is not null && takeoverSetOwnedMethod is not null && takeoverIsOwnedProperty is not null;
    }
}
