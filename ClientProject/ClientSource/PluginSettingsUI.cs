using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>设置页：ISettingsService.OverrideUI 的唯一持有者；改动先存于页面，点“应用”才写入。</summary>
internal static class PluginSettingsUI
{
    /// <summary>提示框标记，避免连点叠出多个同类提示。</summary>
    private const string PromptTag = "workshift.locked.prompt";

    /// <summary>当前设置页对应的配置；服务端拒绝改动后用它回退。</summary>
    private static WorkShiftSettings? currentConfig;

    /// <summary>把页面控件恢复到已生效值；每次重建页面时重建。</summary>
    private static readonly List<Action> resetters = new();

    /// <summary>按键捕获状态：等待玩家按键时不再响应其它来源。</summary>
    private static GUIButton? captureButton;

    private static bool capturing;

    private static bool skipNextFrame;

    internal static void Install(WorkShiftSettings config)
    {
        if (config.Service is not { } service)
        {
            return;
        }

        service.OverrideUI = content => Build(content, config);
    }

    private static void Build(GUIFrame content, WorkShiftSettings config)
    {
        // 构建设置页前按当前作弊状态校正时长下限
        config.EnforceMinMinutes();

        currentConfig = config;
        resetters.Clear();
        capturing = false;

        GUILayoutGroup layout = new(new RectTransform(Vector2.One, content.RectTransform));

        bool permitted = WorkShiftSettings.IsAllowedToChange(GameMain.Client?.MyClient);
        bool roundRunning = WorkShiftSettings.IsRoundRunning;

        // 锁定原因只体现在悬浮描述里，不再在选项下方另起一行说明
        SettingLockKind ReasonFor(bool lockDuringRound)
        {
            if (!permitted)
            {
                return SettingLockKind.Permission;
            }

            return lockDuringRound && roundRunning ? SettingLockKind.Round : SettingLockKind.None;
        }

        // —— 工作班次 ——
        new GUITextBlock(
            new RectTransform(new Vector2(1f, PluginCore.Tuning.SettingsLayout.TitleHeight), layout.RectTransform),
            TextManager.Get("workshift.settings.title"),
            null,
            GUIStyle.SubHeadingFont,
            Alignment.CenterLeft);

        if (config.Find(PluginCore.SettingIds.Length) is WorkShiftIntSetting minutes)
        {
            AddIntRow(layout, minutes, "workshift.lengthminutes", ReasonFor(lockDuringRound: false),
                minutes.SetPending, minutes.PendingValue);
        }

        AddToggle(layout, config.Find(PluginCore.SettingIds.FuelBilling), "workshift.fuelbilling",
            ReasonFor(lockDuringRound: true));

        AddToggle(layout, config.Find(PluginCore.SettingIds.ResearchPerShift), "workshift.researchpershift",
            ReasonFor(lockDuringRound: true));

        // —— 船员 ——
        new GUITextBlock(
            new RectTransform(new Vector2(1f, PluginCore.Tuning.SettingsLayout.TitleHeight), layout.RectTransform),
            TextManager.Get("workshift.settings.title.crew"),
            null,
            GUIStyle.SubHeadingFont,
            Alignment.CenterLeft);

        AddToggle(layout, config.Find(PluginCore.SettingIds.CrewInSub), "workshift.crewinsub",
            ReasonFor(lockDuringRound: false));

        AddToggle(layout, config.Find(PluginCore.SettingIds.StrictOutpostCrew), "workshift.strictoutpostcrew",
            ReasonFor(lockDuringRound: false));

        // —— 快捷键 ——
        new GUITextBlock(
            new RectTransform(new Vector2(1f, PluginCore.Tuning.SettingsLayout.TitleHeight), layout.RectTransform),
            TextManager.Get("workshift.settings.title.hotkey"),
            null,
            GUIStyle.SubHeadingFont,
            Alignment.CenterLeft);

        captureButton = new GUIButton(
            new RectTransform(new Vector2(1f, PluginCore.Tuning.SettingsLayout.KeyRowHeight), layout.RectTransform),
            OutpostKeySetting.PendingKeyName, Alignment.Center, "GUITextBoxNoIcon")
        {
            ToolTip = TextManager.Get("workshift.outposthotkey.description"),
            OnClicked = (button, _) =>
            {
                capturing = true;
                skipNextFrame = true;
                button.Text = TextManager.Get("workshift.outposthotkey.awaiting");
                return true;
            },
        };

        new GUICustomComponent(new RectTransform(Vector2.Zero, layout.RectTransform), null, OnUpdate);
    }

    /// <summary>捕获态下轮询键盘与鼠标，Escape 取消。</summary>
    private static void OnUpdate(float deltaTime, GUICustomComponent component)
    {
        if (!capturing) return;

        // 点击“进入捕获”的那一帧不参与判定，避免把这次鼠标点击当成绑定
        if (skipNextFrame)
        {
            skipNextFrame = false;
            return;
        }

        Keys[] pressed = PlayerInput.GetKeyboardState.GetPressedKeys();
        if (pressed != null && pressed.Length > 0)
        {
            if (pressed.Contains(Keys.Escape)) CancelCapture();
            else ApplyKey(new KeyOrMouse(pressed.First()));
            return;
        }

        if (PlayerInput.PrimaryMouseButtonClicked()) ApplyKey(new KeyOrMouse(MouseButton.PrimaryMouse));
        else if (PlayerInput.SecondaryMouseButtonClicked()) ApplyKey(new KeyOrMouse(MouseButton.SecondaryMouse));
        else if (PlayerInput.MidButtonClicked()) ApplyKey(new KeyOrMouse(MouseButton.MiddleMouse));
        else if (PlayerInput.Mouse4ButtonClicked()) ApplyKey(new KeyOrMouse(MouseButton.MouseButton4));
        else if (PlayerInput.Mouse5ButtonClicked()) ApplyKey(new KeyOrMouse(MouseButton.MouseButton5));
        else if (PlayerInput.MouseWheelUpClicked()) ApplyKey(new KeyOrMouse(MouseButton.MouseWheelUp));
        else if (PlayerInput.MouseWheelDownClicked()) ApplyKey(new KeyOrMouse(MouseButton.MouseWheelDown));
    }

    private static void ApplyKey(KeyOrMouse key)
    {
        if (key.Key == Keys.None && key.MouseButton == MouseButton.None)
        {
            CancelCapture();
            return;
        }

        OutpostKeySetting.SetPending(key.ToString());

        capturing = false;
        RefreshKeyButton();
    }

    private static void CancelCapture()
    {
        capturing = false;
        RefreshKeyButton();
    }

    /// <summary>卸载时断开按键按钮的回调。</summary>
    internal static void Remove()
    {
        if (captureButton is { } button)
        {
            button.OnClicked = null;
        }

        captureButton = null;
        capturing = false;
        currentConfig = null;
        resetters.Clear();
    }

    /// <summary>按键名被外部改动（重置设置等）时刷新按钮文字。</summary>
    internal static void RefreshKeyButton()
    {
        if (captureButton != null) captureButton.Text = OutpostKeySetting.PendingKeyName;
    }

    /// <summary>按锁定原因挑选悬浮描述：锁住时用锁定说明替换原本的功能说明。</summary>
    private static LocalizedString Tooltip(string textKey, SettingLockKind reason) => reason switch
    {
        SettingLockKind.Round => TextManager.Get("workshift.settings.locked.round"),
        SettingLockKind.Permission => TextManager.Get("workshift.settings.readonly"),
        _ => TextManager.Get(textKey + ".tooltip"),
    };

    /// <summary>统一的开关行：标签写在勾选框内，只写待应用值，点“应用”时才真正生效。</summary>
    private static void AddToggle(
        GUILayoutGroup layout, ISetting? setting, string textKey, SettingLockKind reason)
    {
        if (setting is not WorkShiftBoolSetting toggle)
        {
            return;
        }

        bool editable = reason == SettingLockKind.None;

        GUITickBox box = new(
            new RectTransform(
                new Vector2(1f, PluginCore.Tuning.SettingsLayout.RowHeight), layout.RectTransform),
            TextManager.Get(textKey))
        {
            ToolTip = Tooltip(textKey, reason),
            Enabled = editable,
        };

        box.SetSelected(toggle.PendingValue, callOnSelected: false);
        if (!editable)
        {
            box.TextColor = GUIStyle.TextColorDim;
        }

        resetters.Add(() => box.SetSelected(toggle.PendingValue, callOnSelected: false));

        box.OnSelected = tickBox =>
        {
            toggle.SetPending(tickBox.Selected);
            return true;
        };
    }

    /// <summary>数值行：左侧标签，右侧数字输入框；只写待应用值。</summary>
    private static void AddIntRow(
        GUILayoutGroup layout, WorkShiftIntSetting setting, string textKey, SettingLockKind reason,
        Action<int> onChange, int initial)
    {
        bool editable = reason == SettingLockKind.None;
        bool reverting = false;
        float labelWidth = PluginCore.Tuning.SettingsLayout.LabelWidth;

        GUILayoutGroup row = new(
            new RectTransform(
                new Vector2(1f, PluginCore.Tuning.SettingsLayout.RowHeight), layout.RectTransform),
            isHorizontal: true);
        GUITextBlock label = new(
            new RectTransform(new Vector2(labelWidth, 1f), row.RectTransform),
            TextManager.Get(textKey),
            textAlignment: Alignment.CenterLeft);

        GUINumberInput input = new(
            new RectTransform(new Vector2(1f - labelWidth, 1f), row.RectTransform), NumberType.Int)
        {
            ToolTip = Tooltip(textKey, reason),
            MinValueInt = setting.Range.X,
            MaxValueInt = setting.Range.Y,
            ValueStep = setting.StepValue,
            IntValue = initial,
            Enabled = editable,
        };

        if (!editable)
        {
            label.TextColor = GUIStyle.TextColorDim;
        }

        // 复位时不回写待应用值，避免把控件值当成用户输入
        resetters.Add(() =>
        {
            reverting = true;
            input.IntValue = setting.PendingValue;
            reverting = false;
        });

        input.OnValueChanged = numberInput =>
        {
            if (reverting)
            {
                return;
            }

            onChange(numberInput.IntValue);
        };
    }

    /// <summary>把页面控件复位到各自设置的待应用值。</summary>
    private static void ResetControls()
    {
        foreach (Action reset in resetters)
        {
            reset();
        }
    }

    /// <summary>待应用值被外部改写后同步显示（原版“恢复默认”走这条路径）。</summary>
    internal static void RefreshFromPending()
    {
        try
        {
            ResetControls();
            RefreshKeyButton();
        }
        catch (Exception e)
        {
            PluginCore.LogError("Failed to refresh work shift setting controls: " + e.Message);
        }
    }

    /// <summary>本地判定为锁定（单机 / 主机）：复位控件并提示。</summary>
    internal static void OnLockedLocally(SettingLockKind kind)
    {
        ResetControls();
        ShowPrompt(kind == SettingLockKind.Permission
            ? "workshift.settings.readonly"
            : "workshift.settings.locked.round.prompt");
    }

    /// <summary>服务端拒绝改动：回退待应用值、复位控件、弹提示，并拉取一次权威设置。</summary>
    internal static void OnSettingsRejected(int code)
    {
        currentConfig?.RevertLockedSettings();
        ResetControls();

        ShowPrompt(code == ResultCode.NoPermission
            ? "workshift.settings.readonly"
            : "workshift.settings.locked.round.prompt");
        RequestSettingsResync();
    }

    /// <summary>拉取一次服务端权威设置，覆盖本地可能已经偏离的值。</summary>
    private static void RequestSettingsResync()
    {
        try
        {
            typeof(ISettingsService).Assembly
                .GetType("Barotrauma.Plugins.SettingsService")
                ?.GetMethod("ClientRequestSettings", BindingFlags.Public | BindingFlags.Static)
                ?.Invoke(null, null);
        }
        catch
        {
            // 取不到就不重同步，至少本地已经回退
        }
    }

    /// <summary>弹出提示框；同类提示不重复叠加。</summary>
    private static void ShowPrompt(string textKey)
    {
        if (GUIMessageBox.VisibleBox?.UserData as string == PromptTag)
        {
            return;
        }

        new GUIMessageBox(
            TextManager.Get("workshift.settings.title"),
            TextManager.Get(textKey))
        {
            UserData = PromptTag,
        };
    }
}
