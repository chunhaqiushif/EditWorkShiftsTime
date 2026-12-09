using Barotrauma;

namespace EditWorkShiftsTime;

/// <summary>本模组的可调参数，集中在此以免散落到各模块。</summary>
internal static partial class PluginCore
{
    /// <summary>可调参数集合。</summary>
    internal static class Tuning
    {
    /// <summary>工作班次时长的取值范围与默认值（分钟）。</summary>
    internal static class Shift
    {
        /// <summary>未启用作弊时的最短班次长度。</summary>
        internal const int MinMinutes = 10;

        /// <summary>启用作弊后允许的最短班次长度。</summary>
        internal const int CheatMinMinutes = 1;

        /// <summary>最长班次长度。</summary>
        internal const int MaxMinutes = 60;

        /// <summary>默认班次长度，与原版一致。</summary>
        internal const int DefaultMinutes = 10;
    }

    /// <summary>潜艇消耗补偿倍率的取值范围与默认值。</summary>
    internal static class Compensation
    {
        internal const float Min = 1f;
        internal const float Max = 2f;
        internal const float Default = 1.05f;

        /// <summary>界面上的步进值。</summary>
        internal const float Step = 0.1f;
    }

    /// <summary>改时长后当前班次至少保留的剩余时间。</summary>
    internal static class ShiftChange
    {
        /// <summary>默认保留的剩余分钟数，0 表示不设下限。</summary>
        internal const int DefaultMinRemainingMinutes = 1;

        internal const float MinRemainingSeconds = DefaultMinRemainingMinutes * 60f;
    }

    /// <summary>班次派发器的检查间隔（秒）。</summary>
    internal const float TickerInterval = 0.25f;

    /// <summary>哨站反应堆每个世界步扣除一根燃料棒的比例。</summary>
    internal const float ReactorFractionPerStep = 0.2f;

    /// <summary>己方哨站与设备缓存的刷新间隔（秒）。</summary>
    internal const float OutpostCacheInterval = 1f;

    /// <summary>“应用”会连续写入多个锁定设置，此窗口内的请求合并为一次。</summary>
    internal const float SettingRequestCoalesceWindow = 0.1f;

    /// <summary>等待关卡过渡结束的最长时间（秒）。</summary>
    internal const float RoundRestartTimeout = 30f;

    /// <summary>单回合可推进的最大世界步数，与原版上限一致。</summary>
    internal static readonly float MaxWorldSteps = CampaignMode.MaxWorldStepsPerRound;

    /// <summary>设置页的布局尺寸。</summary>
    internal static class SettingsLayout
    {
        internal const float TitleHeight = 0.08f;
        internal const float RowHeight = 0.07f;
        internal const float LabelWidth = 0.6f;
    }

    /// <summary>战役地图 HUD 的绘制偏移。</summary>
    internal static class MapHudLayout
    {
        /// <summary>原版 LAT / LON 文本相对地图矩形左上角的偏移。</summary>
        internal const float AnchorInset = 5f;

        /// <summary>本段文本与 LAT / LON 之间的间距。</summary>
        internal const float Gap = 16f;
    }
    }
}
