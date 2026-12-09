using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>设置页：ISettingsService.OverrideUI 的唯一持有者；改动先存于页面，点“应用”才写入。</summary>
internal static class PluginSettingsUI
{
    private const float TitleHeight = 0.08f;
    private const float RowHeight = 0.07f;
    private const float LabelWidth = 0.6f;
    private const float CompensationStep = 0.1f;

    /// <summary>提示框标记，避免连点叠出多个同类提示。</summary>
    private const string PromptTag = "workshift.locked.prompt";

    /// <summary>当前设置页对应的配置；服务端拒绝改动后用它回退。</summary>
    private static WorkShiftConfig? currentConfig;

    /// <summary>把页面控件恢复到已生效值；每次重建页面时重建。</summary>
    private static readonly List<Action> resetters = new();

    /// <summary>选项不可修改的原因：决定鼠标悬浮描述显示哪一句。</summary>
    private enum LockReason
    {
        /// <summary>可正常修改。</summary>
        None,

        /// <summary>巡回进行中，该项被锁住。</summary>
        Round,

        /// <summary>当前客户端没有修改权限。</summary>
        Permission,
    }

    internal static void Install(WorkShiftConfig config)
    {
        if (config.Service is not { } service)
        {
            return;
        }

        service.OverrideUI = content => Build(content, config);
    }

    private static void Build(GUIFrame content, WorkShiftConfig config)
    {
        // 构建设置页前按当前作弊状态校正时长下限
        config.EnforceMinMinutes();

        currentConfig = config;
        resetters.Clear();

        GUILayoutGroup layout = new(new RectTransform(Vector2.One, content.RectTransform));

        bool permitted = WorkShiftConfig.IsAllowedToChange(GameMain.Client?.MyClient);
        bool roundRunning = WorkShiftConfig.IsRoundRunning;

        // 锁定原因只体现在悬浮描述里，不再在选项下方另起一行说明
        LockReason ReasonFor(bool lockDuringRound)
        {
            if (!permitted)
            {
                return LockReason.Permission;
            }

            return lockDuringRound && roundRunning ? LockReason.Round : LockReason.None;
        }

        // —— 工作班次 ——
        new GUITextBlock(
            new RectTransform(new Vector2(1f, TitleHeight), layout.RectTransform),
            TextManager.Get("workshift.settings.title"),
            null,
            GUIStyle.SubHeadingFont,
            Alignment.CenterLeft);

        if (config.Find(WorkShiftConfig.LengthId) is WorkShiftIntSetting minutes)
        {
            AddIntRow(layout, minutes, "workshift.lengthminutes", ReasonFor(lockDuringRound: false),
                minutes.SetPending, minutes.PendingValue);
        }
        // —— 哨站燃料 ——
        new GUITextBlock(
            new RectTransform(new Vector2(1f, TitleHeight), layout.RectTransform),
            TextManager.Get("workshift.settings.title.fuel"),
            null,
            GUIStyle.SubHeadingFont,
            Alignment.CenterLeft);

        AddToggle(layout, config.Find(WorkShiftConfig.BillingId), "workshift.fuelbilling",
            ReasonFor(lockDuringRound: true));

        if (config.Find(WorkShiftConfig.CompensationId) is WorkShiftFloatSetting compensation)
        {
            AddFloatRow(layout, compensation, "workshift.fuelcompensation", ReasonFor(lockDuringRound: true),
                compensation.SetPending, compensation.PendingValue);
        }

        // —— 船员 ——
        new GUITextBlock(
            new RectTransform(new Vector2(1f, TitleHeight), layout.RectTransform),
            TextManager.Get("workshift.settings.title.crew"),
            null,
            GUIStyle.SubHeadingFont,
            Alignment.CenterLeft);

        AddToggle(layout, config.Find(WorkShiftConfig.CrewInSubId), "workshift.crewinsub",
            ReasonFor(lockDuringRound: false));

        // —— 研究 ——
        new GUITextBlock(
            new RectTransform(new Vector2(1f, TitleHeight), layout.RectTransform),
            TextManager.Get("workshift.settings.title.research"),
            null,
            GUIStyle.SubHeadingFont,
            Alignment.CenterLeft);

        AddToggle(layout, config.Find(WorkShiftConfig.ResearchPerShiftId), "workshift.researchpershift",
            ReasonFor(lockDuringRound: true));
    }

    /// <summary>按锁定原因挑选悬浮描述：锁住时用锁定说明替换原本的功能说明。</summary>
    private static LocalizedString Tooltip(string textKey, LockReason reason) => reason switch
    {
        LockReason.Round => TextManager.Get("workshift.settings.locked.round"),
        LockReason.Permission => TextManager.Get("workshift.settings.readonly"),
        _ => TextManager.Get(textKey + ".tooltip"),
    };

    /// <summary>
    /// 统一的开关行：标签写在勾选框内，只写待应用值，点“应用”时才真正生效。
    /// </summary>
    private static void AddToggle(
        GUILayoutGroup layout, ISetting? setting, string textKey, LockReason reason)
    {
        if (setting is not WorkShiftBoolSetting toggle)
        {
            return;
        }

        bool editable = reason == LockReason.None;

        GUITickBox box = new(
            new RectTransform(new Vector2(1f, RowHeight), layout.RectTransform),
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

    private static void AddIntRow(
        GUILayoutGroup layout, WorkShiftIntSetting setting, string textKey, LockReason reason, Action<int> onChange, int initial)
    {
        bool editable = reason == LockReason.None;

        GUILayoutGroup row = new(new RectTransform(new Vector2(1f, RowHeight), layout.RectTransform), isHorizontal: true);
        GUITextBlock label = new(
            new RectTransform(new Vector2(LabelWidth, 1f), row.RectTransform),
            TextManager.Get(textKey),
            textAlignment: Alignment.CenterLeft);

        GUINumberInput input = new(
            new RectTransform(new Vector2(1f - LabelWidth, 1f), row.RectTransform), NumberType.Int)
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

        input.OnValueChanged = numberInput => onChange(numberInput.IntValue);
    }

    private static void AddFloatRow(
        GUILayoutGroup layout, FloatSetting setting, string textKey, LockReason reason,
        Action<float> onChange, float initial)
    {
        bool editable = reason == LockReason.None;
        bool reverting = false;

        GUILayoutGroup row = new(new RectTransform(new Vector2(1f, RowHeight), layout.RectTransform), isHorizontal: true);
        GUITextBlock label = new(
            new RectTransform(new Vector2(LabelWidth, 1f), row.RectTransform),
            TextManager.Get(textKey),
            textAlignment: Alignment.CenterLeft);

        GUINumberInput input = new(
            new RectTransform(new Vector2(1f - LabelWidth, 1f), row.RectTransform), NumberType.Float)
        {
            ToolTip = Tooltip(textKey, reason),
            MinValueFloat = setting.Range.X,
            MaxValueFloat = setting.Range.Y,
            ValueStep = CompensationStep,
            DecimalsToDisplay = 2,
            FloatValue = initial,
            Enabled = editable,
        };

        if (!editable)
        {
            label.TextColor = GUIStyle.TextColorDim;
        }

        resetters.Add(() =>
        {
            reverting = true;
            input.FloatValue = setting.PendingValue;
            reverting = false;
        });

        input.OnValueChanged = numberInput =>
        {
            if (reverting)
            {
                return;
            }

            float value = MathF.Round(numberInput.FloatValue / CompensationStep) * CompensationStep;
            onChange(value);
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

        ShowPrompt(code == 2 ? "workshift.settings.readonly" : "workshift.settings.locked.round.prompt");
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
