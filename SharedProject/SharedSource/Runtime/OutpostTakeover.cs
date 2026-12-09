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

    /// <summary>取得哨站管理权限；未停靠哨站或 DLC 不可用时返回 false。</summary>
    internal static bool TryTakeOver()
    {
        try
        {
            if (!Level.IsLoadedOutpost
                || Level.Loaded?.StartLocation is not { } location
                || !TryResolveOutpostType())
            {
                return false;
            }

            object? data = takeoverGetDataMethod!.Invoke(null, new object[] { location });
            if (data is null)
            {
                return false;
            }

            // SetPlayerOwned(bool isPlayerOwned, bool force, bool createMessageBox, bool createNetworkEvent)
            takeoverSetOwnedMethod!.Invoke(data, new object[] { true, true, false, true });
            return true;
        }
        catch (Exception e)
        {
            LogError("Outpost takeover failed: " + e.Message);
            return false;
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

        return takeoverGetDataMethod is not null && takeoverSetOwnedMethod is not null && takeoverIsOwnedProperty is not null;
    }
}
