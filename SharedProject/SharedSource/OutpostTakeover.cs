using Barotrauma;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>把当前停靠的哨站转为玩家所有；DLC 的 PersistentOutpostData 不可编译期引用，故用反射调用。</summary>
internal static class OutpostTakeover
{
    private static Type? dataType;
    private static MethodInfo? getDataMethod;
    private static MethodInfo? setOwnedMethod;
    private static PropertyInfo? isOwnedProperty;

    /// <summary>当前停靠的哨站是否已归玩家所有。</summary>
    internal static bool IsCurrentOutpostOwned()
    {
        if (!Level.IsLoadedOutpost || Level.Loaded?.StartLocation is not { } location)
        {
            return false;
        }

        if (!TryResolveType(out Type _))
        {
            return false;
        }

        object? data = getDataMethod?.Invoke(null, new object[] { location });
        return data is not null && isOwnedProperty?.GetValue(data) is true;
    }

    /// <summary>取得哨站管理权限；未停靠哨站或 DLC 不可用时返回 false。</summary>
    internal static bool TryTakeOver()
    {
        if (!Level.IsLoadedOutpost || Level.Loaded?.StartLocation is not { } location)
        {
            return false;
        }

        if (!TryResolveType(out Type type))
        {
            return false;
        }

        object? data = getDataMethod!.Invoke(null, new object[] { location });
        if (data is null)
        {
            return false;
        }

        // SetPlayerOwned(bool isPlayerOwned, bool force, bool createMessageBox, bool createNetworkEvent)
        setOwnedMethod!.Invoke(data, new object[] { true, true, false, true });
        return true;
    }

    private static bool TryResolveType(out Type type)
    {
        if (dataType is not null)
        {
            type = dataType;
            return true;
        }

        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type? found;
            try
            {
                found = assembly.GetType("HomeAndHarbor.PersistentOutpostData", throwOnError: false);
            }
            catch
            {
                continue;
            }

            if (found is null)
            {
                continue;
            }

            dataType = found;
            getDataMethod = found.GetMethod(
                "GetPersistentOutpostData", BindingFlags.Public | BindingFlags.Static,
                null, new[] { typeof(Location) }, null);
            setOwnedMethod = found.GetMethod("SetPlayerOwned", BindingFlags.Public | BindingFlags.Instance);
            isOwnedProperty = found.GetProperty("IsPlayerOwned", BindingFlags.Public | BindingFlags.Instance);
            type = found;
            return true;
        }

        type = typeof(object);
        return false;
    }
}
