using Barotrauma;
using HarmonyLib;
using System.Collections.Generic;

namespace EditWorkShiftsTime;

/// <summary>
/// 回合结束时统一推进世界，并在这里把己方哨站的燃料一次结算掉。
/// <para>
/// 「下一工作班次」按钮按原版语义推进：只算整班，不足一班的零头舍去，最少 1 班，
/// 该步数由调用方算出后通过 <see cref="Request"/> 指定。
/// </para>
/// </summary>
[HarmonyPatch(typeof(Map), nameof(Map.ProgressWorld), new[]
{
    typeof(CampaignMode), typeof(CampaignMode.TransitionType), typeof(int),
    typeof(Location), typeof(IReadOnlyCollection<Mission>)
})]
internal static class WorkShiftExtraStepPatch
{
    /// <summary>待应用的目标步数；-1 表示没有请求，沿用原版算出的值。</summary>
    private static int pendingTarget = -1;

    /// <summary>请求本次世界推进直接使用指定步数（「下一工作班次」用）。</summary>
    internal static void Request(int targetSteps) => pendingTarget = targetSteps;

    /// <summary>丢弃未消费的请求（新回合开始时调用）。</summary>
    internal static void Clear() => pendingTarget = -1;

    private static void Prefix(ref int steps, CampaignMode.TransitionType __1)
    {
        try
        {
            if (pendingTarget >= 0)
            {
                steps = pendingTarget;
                pendingTarget = -1;
            }

            // 燃料与食物一样，按世界步在回合结束时批量结算
            PluginCore.SettleRound(steps);

            // 按班次结算的模块（研究点等）补齐到本次推进的步数：
            // 航道回合通常短于一整班，回合内派发器不会触发，原版那次又已被拦截。
            PluginCore.SettleShifts(steps);
        }
        catch (Exception e)
        {
            PluginCore.LogError("World progress hook failed: " + e.Message);
        }
    }
}
