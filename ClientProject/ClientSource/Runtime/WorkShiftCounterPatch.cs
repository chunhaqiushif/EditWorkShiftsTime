using Barotrauma;
using HarmonyLib;

namespace EditWorkShiftsTime;

/// <summary>
/// 战役界面「当前班次剩余时间」按原版 10 分钟换算，班次变长后显示会错，
/// 这里在计数器构建完成后替换该文本块的取值回调。
/// </summary>
[HarmonyPatch(typeof(TabMenu), nameof(TabMenu.CreateWorldStepCounter))]
internal static class WorkShiftCounterPatch
{
    private static void Postfix(GUIComponent __result)
    {
        try
        {
            if (__result == null)
            {
                return;
            }

            // 计数器内只有「已过班次」与「剩余时间」两个文本块带取值回调，后者创建在后
            GUITextBlock? remainingLabel = null;
            foreach (GUITextBlock textBlock in __result.GetAllChildren<GUITextBlock>())
            {
                if (textBlock.TextGetter != null)
                {
                    remainingLabel = textBlock;
                }
            }

            if (remainingLabel == null)
            {
                return;
            }

            remainingLabel.TextGetter = GetRemainingTimeText;
        }
        catch (Exception e)
        {
            PluginCore.LogError("World step counter hook failed: " + e.Message);
        }
    }

    /// <summary>按设置的班次长度计算当前班次剩余时间（分:秒）。</summary>
    private static LocalizedString GetRemainingTimeText()
    {
        float roundDuration = GameMain.GameSession?.RoundDuration ?? 0f;

        int remainingSeconds = Plugin.Config?.GetRemainingSeconds(roundDuration)
                               ?? PluginCore.Tuning.Shift.DefaultMinutes * 60;

        return TextManager.GetWithVariable(
            "timeonmission.remainingvalue",
            "[remaining]",
            $"{remainingSeconds / 60}:{remainingSeconds % 60:00}");
    }
}
