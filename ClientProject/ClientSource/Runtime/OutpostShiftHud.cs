using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace EditWorkShiftsTime;

/// <summary>哨站管理 HUD 按钮下方的班次状态行，格式 [已过班次/上限]MM:SS。</summary>
internal static class OutpostShiftHud
{
    private const string ButtonUserData = "OutpostManagementUI";

    private static GUITextBlock? textBlock;
    private static GUIButton? anchoredButton;
    private static string? cache;

    internal static void Install(ISimpleHookService hooks)
    {
        hooks.RegisterHook<PluginOnPreUpdateDelegate>(OnPreUpdate);
    }

    /// <summary>跟随 HUD 按钮的创建与销毁，并刷新状态行文本。</summary>
    private static void OnPreUpdate(float deltaTime)
    {
        try
        {
            GUIButton? button = FindButton();
            if (button is null)
            {
                textBlock = null;
                anchoredButton = null;
                return;
            }

            if (textBlock?.RectTransform.Parent is null || anchoredButton != button)
            {
                Create(button);
            }

            if (textBlock is null)
            {
                return;
            }

            bool visible = PluginCore.IsCurrentOutpostOwned();
            textBlock.Visible = visible;
            if (!visible)
            {
                return;
            }

            string text = FormatStatus();
            if (text == cache)
            {
                return;
            }

            cache = text;
            textBlock.Text = text;
        }
        catch (Exception e)
        {
            PluginCore.LogError("Outpost shift HUD update failed: " + e.Message);
        }
    }

    private static GUIButton? FindButton()
        => GameMain.GameSession?.TopLeftButtonGroup?.GetChildByUserData(ButtonUserData) as GUIButton;

    /// <summary>在按钮正下方挂一行小字（无底框，仅绘制文字）。</summary>
    private static void Create(GUIButton button)
    {
        textBlock = new GUITextBlock(
            new RectTransform(
                new Point(GUI.IntScale(150), GUI.IntScale(18)),
                button.RectTransform,
                Anchor.BottomCenter,
                Pivot.TopCenter),
            "", Color.White, GUIStyle.SmallFont, Alignment.Center, style: null)
        {
            CanBeFocused = false,
        };

        anchoredButton = button;
        cache = null;
    }

    private static string FormatStatus()
    {
        int elapsed;
        int remaining;

        if (PluginCore.IsSnapshotActive)
        {
            elapsed = PluginCore.ElapsedSteps;
            remaining = PluginCore.RemainingSeconds;
        }
        else if (Plugin.Config is { } config)
        {
            float roundDuration = GameMain.GameSession?.RoundDuration ?? 0f;
            elapsed = (int)MathF.Floor(
                config.GetElapsedWorldSteps(roundDuration, CampaignMode.TransitionType.None));
            remaining = config.GetRemainingSeconds(roundDuration);
        }
        else
        {
            return string.Empty;
        }

        elapsed = Math.Clamp(elapsed, 0, CampaignMode.MaxWorldStepsPerRound);

        // 已达到单回合上限：只显示班次计数，不再显示计时
        if (elapsed >= CampaignMode.MaxWorldStepsPerRound)
        {
            return $"[{elapsed}/{CampaignMode.MaxWorldStepsPerRound}]";
        }

        remaining = Math.Max(0, remaining);
        return $"[{elapsed}/{CampaignMode.MaxWorldStepsPerRound}]{remaining / 60:00}:{remaining % 60:00}";
    }
}
