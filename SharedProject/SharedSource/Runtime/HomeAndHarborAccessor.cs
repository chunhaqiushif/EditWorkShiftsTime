using Barotrauma;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>
/// Home &amp; Harbor DLC 的反射访问器：该程序集不可编译期引用，全部类型与成员在此集中解析。
/// 只缓存句柄，不持有业务状态。
/// </summary>
internal static partial class PluginCore
{
    /// <summary>按完整名称查找类型，找不到再退回短名匹配。</summary>
    internal static Type? FindType(string fullName)
    {
        string shortName = fullName[(fullName.LastIndexOf('.') + 1)..];

        Type? byShortName = null;
        foreach (Type type in AllTypes())
        {
            if (type.FullName == fullName)
            {
                return type;
            }

            if (byShortName is null && type.Name == shortName)
            {
                byShortName = type;
            }
        }

        return byShortName;
    }

    /// <summary>遍历所有已加载程序集的类型，跳过加载失败的程序集。</summary>
    internal static IEnumerable<Type> AllTypes()
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            foreach (Type type in SafeGetTypes(assembly))
            {
                yield return type;
            }
        }
    }

    /// <summary>取程序集的类型列表，加载失败时返回空集合。</summary>
    internal static Type[] SafeGetTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch
        {
            return Array.Empty<Type>();
        }
    }

    /// <summary>按完整名称取程序集里的类型，找不到或加载失败时返回 null。</summary>
    internal static Type? TypeFromAssembly(Assembly assembly, string fullName)
    {
        try
        {
            return assembly.GetType(fullName, throwOnError: false);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>在首个含该类型的程序集里取类型（客户端 / 服务端各有一份同名 DLC 类型）。</summary>
    internal static Type? FindTypeInAssemblies(string fullName)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (TypeFromAssembly(assembly, fullName) is { } type)
            {
                return type;
            }
        }

        return null;
    }
}
