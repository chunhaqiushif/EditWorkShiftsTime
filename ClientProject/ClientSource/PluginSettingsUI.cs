using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace EditWorkShiftsTime;

/// <summary>设置页：ISettingsService.OverrideUI 的唯一持有者；改动先存于页面，点“应用”才写入。</summary>
internal static class PluginSettingsUI
{
    private const float TitleHeight = 0.08f;
    private const float RowHeight = 0.07f;
    private const float LabelWidth = 0.6f;
    private const float CompensationStep = 0.1f;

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

        GUILayoutGroup layout = new(new RectTransform(Vector2.One, content.RectTransform));

        bool editable = WorkShiftConfig.IsAllowedToChange(GameMain.Client?.MyClient);

        // —— 工作班次 ——
        new GUITextBlock(
            new RectTransform(new Vector2(1f, TitleHeight), layout.RectTransform),
            TextManager.Get("workshift.settings.title"),
            null,
            GUIStyle.SubHeadingFont,
            Alignment.CenterLeft);

        if (config.Find(WorkShiftConfig.LengthId) is WorkShiftIntSetting minutes)
        {
            AddIntRow(layout, minutes, "workshift.lengthminutes", editable, minutes.SetPending, minutes.PendingValue);
        }

        // —— 哨站燃料 ——
        new GUITextBlock(
            new RectTransform(new Vector2(1f, TitleHeight), layout.RectTransform),
            TextManager.Get("workshift.settings.title.fuel"),
            null,
            GUIStyle.SubHeadingFont,
            Alignment.CenterLeft);

        if (config.Find(WorkShiftConfig.BillingId) is WorkShiftBoolSetting billing)
        {
            GUITickBox box = new(
                new RectTransform(new Vector2(1f, RowHeight), layout.RectTransform),
                TextManager.Get("workshift.fuelbilling"))
            {
                ToolTip = TextManager.Get("workshift.fuelbilling.tooltip"),
                Enabled = editable,
            };

            // 控件只写待应用值，由设置页底部的“应用”统一生效
            box.SetSelected(billing.PendingValue, callOnSelected: false);
            if (!editable)
            {
                box.TextColor = GUIStyle.TextColorDim;
            }

            box.OnSelected = tickBox =>
            {
                billing.SetPending(tickBox.Selected);
                return true;
            };
        }

        if (config.Find(WorkShiftConfig.CompensationId) is WorkShiftFloatSetting compensation)
        {
            AddFloatRow(layout, compensation, "workshift.fuelcompensation", editable, compensation.SetPending, compensation.PendingValue);
        }

        if (!editable)
        {
            new GUITextBlock(
                new RectTransform(new Vector2(1f, 0.1f), layout.RectTransform),
                TextManager.Get("workshift.settings.readonly"),
                GUIStyle.TextColorDim,
                null,
                Alignment.TopLeft,
                wrap: true);
        }
    }

    private static void AddIntRow(
        GUILayoutGroup layout, WorkShiftIntSetting setting, string textKey, bool editable, Action<int> onChange, int initial)
    {
        GUILayoutGroup row = new(new RectTransform(new Vector2(1f, RowHeight), layout.RectTransform), isHorizontal: true);
        GUITextBlock label = new(
            new RectTransform(new Vector2(LabelWidth, 1f), row.RectTransform),
            TextManager.Get(textKey),
            textAlignment: Alignment.CenterLeft);

        GUINumberInput input = new(
            new RectTransform(new Vector2(1f - LabelWidth, 1f), row.RectTransform), NumberType.Int)
        {
            ToolTip = TextManager.Get(textKey + ".tooltip"),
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
        GUILayoutGroup layout, FloatSetting setting, string textKey, bool editable, Action<float> onChange, float initial)
    {
        GUILayoutGroup row = new(new RectTransform(new Vector2(1f, RowHeight), layout.RectTransform), isHorizontal: true);
        GUITextBlock label = new(
            new RectTransform(new Vector2(LabelWidth, 1f), row.RectTransform),
            TextManager.Get(textKey),
            textAlignment: Alignment.CenterLeft);

        GUINumberInput input = new(
            new RectTransform(new Vector2(1f - LabelWidth, 1f), row.RectTransform), NumberType.Float)
        {
            ToolTip = TextManager.Get(textKey + ".tooltip"),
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

        input.OnValueChanged = numberInput =>
        {
            float value = MathF.Round(numberInput.FloatValue / CompensationStep) * CompensationStep;
            onChange(value);
        };
    }
}
