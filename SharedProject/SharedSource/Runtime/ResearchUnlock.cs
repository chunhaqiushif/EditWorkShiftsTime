using Barotrauma;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>立即完成当前正在进行的研究；DLC 的 ResearchManager 不可编译期引用，故用反射调用。</summary>
internal static partial class PluginCore
{
    /// <summary>0 成功，5 没有进行中的研究，8 前置条件已不满足，4 研究系统不可用。</summary>
    internal static int TryFinishCurrentResearch()
    {
        try
        {
            if (GameMain.GameSession?.Campaign is not { } campaign
                || !TryResolveResearchManager(out MethodInfo tryGet, out PropertyInfo activeResearch,
                    out MethodInfo addPoints, out MethodInfo? validate))
            {
                return ResultCode.Failed;
            }

            object?[] args = { campaign, null };
            if (tryGet.Invoke(null, args) is not true || args[1] is null)
            {
                return ResultCode.Failed;
            }

            if (activeResearch.GetValue(args[1]) is null)
            {
                return ResultCode.NoResearch;
            }

            // 1.15.38 起 AddResearchPoints 内部会先跑 ValidateActiveResearch：
            // 前置条件不满足时会清空当前研究且一个点都不加。提前校验，
            // 避免「提示成功但研究毫无变化」。
            if (validate?.Invoke(args[1], null) is false)
            {
                return ResultCode.NoPrerequisites;
            }

            addPoints.Invoke(args[1], new object[] { int.MaxValue });
            return ResultCode.Ok;
        }
        catch (Exception e)
        {
            LogError("Failed to finish research: " + e.Message);
            return ResultCode.Failed;
        }
    }

    private static bool TryResolveResearchManager(
        out MethodInfo tryGet, out PropertyInfo activeResearch, out MethodInfo addPoints, out MethodInfo? validate)
    {
        tryGet = null!;
        activeResearch = null!;
        addPoints = null!;
        validate = null;

        if (FindTypeInAssemblies(TypeNames.ResearchManager) is not { } found)
        {
            return false;
        }

        MethodInfo? get = found.GetMethod(
            "TryGetResearchManagerForCampaign", BindingFlags.Public | BindingFlags.Static);
        PropertyInfo? active = found.GetProperty(
            "ActiveResearch", BindingFlags.Public | BindingFlags.Instance);
        MethodInfo? add = found.GetMethod(
            "AddResearchPoints", BindingFlags.Public | BindingFlags.Instance);

        if (get is null || active is null || add is null)
        {
            return false;
        }

        // 1.29.3 新增；缺失时保持 null，退回旧行为
        validate = found.GetMethod(
            "ValidateActiveResearch", BindingFlags.Public | BindingFlags.Instance, null, Type.EmptyTypes, null);

        tryGet = get;
        activeResearch = active;
        addPoints = add;
        return true;
    }
}
