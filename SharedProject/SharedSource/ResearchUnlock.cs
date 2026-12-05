using Barotrauma;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>立即完成当前正在进行的研究；DLC 的 ResearchManager 不可编译期引用，故用反射调用。</summary>
internal static class ResearchUnlock
{
    /// <summary>0 成功，5 没有进行中的研究，4 研究系统不可用。</summary>
    internal static int TryFinishCurrentResearch()
    {
        if (GameMain.GameSession?.Campaign is not { } campaign)
        {
            return 4;
        }

        if (!TryResolve(out Type managerType, out MethodInfo tryGet, out PropertyInfo activeResearch, out MethodInfo addPoints))
        {
            return 4;
        }

        object?[] args = { campaign, null };
        if (tryGet.Invoke(null, args) is not true || args[1] is null)
        {
            return 4;
        }

        object? research = activeResearch.GetValue(args[1]);
        if (research is null)
        {
            return 5;
        }

        addPoints.Invoke(args[1], new object[] { int.MaxValue });
        return 0;
    }

    private static bool TryResolve(
        out Type managerType, out MethodInfo tryGet, out PropertyInfo activeResearch, out MethodInfo addPoints)
    {
        managerType = typeof(object);
        tryGet = null!;
        activeResearch = null!;
        addPoints = null!;

        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type? found;
            try
            {
                found = assembly.GetType("HomeAndHarbor.ResearchManager", throwOnError: false);
            }
            catch
            {
                continue;
            }

            if (found is null)
            {
                continue;
            }

            MethodInfo? get = found.GetMethod(
                "TryGetResearchManagerForCampaign", BindingFlags.Public | BindingFlags.Static);
            PropertyInfo? active = found.GetProperty("ActiveResearch", BindingFlags.Public | BindingFlags.Instance);
            MethodInfo? add = found.GetMethod("AddResearchPoints", BindingFlags.Public | BindingFlags.Instance);
            if (get is null || active is null || add is null)
            {
                continue;
            }

            managerType = found;
            tryGet = get;
            activeResearch = active;
            addPoints = add;
            return true;
        }

        return false;
    }
}
