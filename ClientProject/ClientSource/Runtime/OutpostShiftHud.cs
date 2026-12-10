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

    /// <summary>卸载时注销回调。</summary>
    internal static void Uninstall(ISimpleHookService hooks)
    {
        hooks.DeregisterHook<PluginOnPreUpdateDelegate>(OnPreUpdate);
    }

    /// <summary>卸载时移除挂在原版按钮下方的文本行。</summary>
    internal static void Remove()
    {
        if (textBlock is { } block && block.Parent is { } parent)
        {
            parent.RemoveChild(block);
        }

        textBlock = null;
        anchoredButton = null;
        cache = null;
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

            // 航路内不显示倒计时：班次在航路里不实时结算，显示出来只会让玩家困惑
            if (!Level.IsLoadedOutpost)
            {
                textBlock.Visible = false;
                cache = null;   // 重新进站时强制刷新一次文本
                return;
            }

            // 班次计时在自家哨站与别家哨站都有效，因此不按哨站归属隐藏
            string text = FormatStatus(out Color color);
            bool visible = !string.IsNullOrEmpty(text);

            textBlock.Visible = visible;
            if (!visible)
            {
                return;
            }

            textBlock.TextColor = color;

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

    /// <summary>组装状态行文本，并按剩余时间给出颜色。空文本表示当前不显示。</summary>
    private static string FormatStatus(out Color color)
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
            color = Color.White;
            return string.Empty;
        }

        elapsed = Math.Clamp(elapsed, 0, CampaignMode.MaxWorldStepsPerRound);

        // 已达到单回合上限：只显示班次计数，不再显示计时
        if (elapsed >= CampaignMode.MaxWorldStepsPerRound)
        {
            color = GUIStyle.TextColorDim.Value;
            return $"[{elapsed}/{CampaignMode.MaxWorldStepsPerRound}]";
        }

        remaining = Math.Max(0, remaining);
        color = GetCountdownColor(remaining);
        return $"[{elapsed}/{CampaignMode.MaxWorldStepsPerRound}]{remaining / 60:00}:{remaining % 60:00}";
    }

    /// <summary>剩余时间配色：超过 1 分钟灰、1 分钟及以内黄、不足 30 秒红。</summary>
    private static Color GetCountdownColor(int remainingSeconds)
    {
        if (remainingSeconds < PluginCore.Tuning.CountdownColors.RedBelow)
        {
            return Color.Red;
        }

        return remainingSeconds <= PluginCore.Tuning.CountdownColors.YellowAtOrBelow
            ? Color.Yellow
            : GUIStyle.TextColorDim.Value;
    }
}
