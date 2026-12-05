using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>
/// 工作班次（world step）长度设置。
/// 原版 <see cref="CampaignMode"/> 以 10 分钟为一班次（常量 WorldStepLengthMinutes），此处改为可配置。
/// </summary>
internal sealed class WorkShiftConfig
{
    /// <summary>设置项标识。</summary>
    internal static readonly Identifier LengthId = "workshift.lengthminutes".ToIdentifier();

    /// <summary>未启用作弊时的最短班次长度（分钟）。</summary>
    internal const int MinMinutes = 10;

    /// <summary>启用作弊后允许的最短班次长度（分钟）。</summary>
    internal const int CheatMinMinutes = 1;

    internal const int MaxMinutes = 60;
    internal const int DefaultMinutes = 10;

    /// <summary>当前允许的最短班次长度：启用作弊时可降到 1 分钟。</summary>
    private static int EffectiveMinMinutes => WorkShiftCommand.CheatsEnabled ? CheatMinMinutes : MinMinutes;

    /// <summary>
    /// 改时长后当前班次至少保留的剩余时间（分钟），0 表示不设下限。
    /// </summary>
    internal const int DefaultMinRemainingMinutes = 1;

    private const float MinRemainingSeconds = DefaultMinRemainingMinutes * 60f;

    private static readonly float MaxSteps = CampaignMode.MaxWorldStepsPerRound;

    /// <summary>Client.IsServerOwner 在部分引用程序集中不存在，运行时按需反射。</summary>
    private static readonly PropertyInfo? ServerOwnerProperty = typeof(Client).GetProperty("IsServerOwner");

    private readonly ISettingsService? service;

    private WorkShiftIntSetting? lengthSetting;

    /// <summary>下限校正的重入保护（Set 会回调 OnLengthChanged）。</summary>
    private bool enforcingMin;

    /// <summary>换算基准所在时刻的回合时长。</summary>
    private float baseRoundDuration;

    /// <summary>换算基准时刻已推进的班次数（含小数）。</summary>
    private float baseSteps;

    /// <summary>当前换算使用的时长（分钟），用于检测设置改动。</summary>
    private int appliedMinutes = DefaultMinutes;

    /// <summary>本回合是否已按某个时长开始计时；false 表示首次定锚，直接采用当前设置。</summary>
    private bool started;

    /// <summary>上次已打印的时长（分钟），避免重复输出。</summary>
    private int loggedMinutes = -1;

    internal WorkShiftConfig(ISettingsService? service) => this.service = service;

    /// <summary>当前生效的班次长度（分钟），限制在 MinMinutes~MaxMinutes 之间。</summary>
    internal int Minutes => Math.Clamp(lengthSetting?.Value ?? DefaultMinutes, EffectiveMinMinutes, MaxMinutes);

    /// <summary>当前生效的班次长度（秒）。</summary>
    internal float Seconds => Minutes * 60f;

    internal void Register()
    {
        if (service == null)
        {
            Plugin.DebugConsole.NewMessage("Settings service unavailable; using the default 10-minute work shift.", Color.Yellow);
            return;
        }

        lengthSetting = AddIntSetting(
            LengthId, DefaultMinutes, "workshift.lengthminutes", EffectiveMinMinutes, MaxMinutes);

        service.Load();
        EnforceMinMinutes();
    }

    /// <summary>按作弊状态校正下限：未启用作弊时把低于 10 分钟的值拉回 10 分钟。</summary>
    internal void EnforceMinMinutes()
    {
        if (lengthSetting is null || enforcingMin)
        {
            return;
        }

        enforcingMin = true;
        try
        {
            int min = EffectiveMinMinutes;
            Point range = new(min, MaxMinutes);
            if (lengthSetting.Range != range)
            {
                lengthSetting.ApplyRange(range);
            }

            if (lengthSetting.Value < min)
            {
                lengthSetting.Set(min);
            }
        }
        finally
        {
            enforcingMin = false;
        }
    }

    private WorkShiftIntSetting AddIntSetting(Identifier id, int defaultValue, string textKey, int min, int max)
    {
        WorkShiftIntSetting setting = new(
            id, defaultValue, TextManager.Get(textKey), OnLengthChanged, EnforceMinMinutes)
        {
            ShowInUI = true,
            ToolTip = TextManager.Get(textKey + ".tooltip"),
            Range = new Point(min, max),
            StepValue = 1,
            SyncMode = SettingSyncMode.ServerAuthority,
            IsAllowedToSet = (setting, client) =>
            {
                // 设置界面刷新时顺带校正下限（作弊开关变化后无需轮询）
                EnforceMinMinutes();
                return IsAllowedToChange(client);
            },
        };

        service!.RegisterSetting(setting);
        return setting;
    }

    /// <summary>时长变动后：先按作弊状态校正下限，再打印并写入磁盘。</summary>
    private void OnLengthChanged()
    {
        EnforceMinMinutes();
        LogLength();
        SaveIfAuthority();
    }

    /// <summary>打印当前工作班次时长，相同数值不重复输出。</summary>
    private void LogLength()
    {
        int minutes = Minutes;
        if (minutes == loggedMinutes)
        {
            return;
        }

        loggedMinutes = minutes;
        Plugin.DebugConsole.NewMessage(
            WorkShiftText.Format("workshift.log.duration", ("[minutes]", minutes.ToString())), Color.Lime);
    }

    /// <summary>加载完成时打印一次时长；纯客户端不知道服务端的真实值，等收到下发后再打印。</summary>
    internal void LogLoadedLength()
    {
        if (GameMain.NetworkMember is { IsClient: true })
        {
            return;
        }

        LogLength();
    }

    /// <summary>按当前班次长度换算本回合已推进的世界步数，语义与原版 GetElapsedWorldSteps 一致。</summary>
    internal float GetElapsedWorldSteps(float roundDuration, CampaignMode.TransitionType transitionType)
    {
        float steps = ComputeCurrentSteps(roundDuration);

        if (transitionType is CampaignMode.TransitionType.ProgressToNextLocation
            or CampaignMode.TransitionType.ProgressToNextEmptyLocation)
        {
            steps = MathF.Max(1f, steps);
        }

        return MathF.Min(steps, MaxSteps);
    }

    /// <summary>当前班次的剩余时间（秒）。</summary>
    internal int GetRemainingSeconds(float roundDuration)
    {
#if CLIENT
        if (WorkShiftSnapshot.IsActive)
        {
            return Math.Max(0, WorkShiftSnapshot.RemainingSeconds);
        }
#endif
        Rebase(roundDuration);

        float steps = MathF.Min(ComputeSteps(roundDuration), MaxSteps);
        float fraction = steps - MathF.Floor(steps);

        return (int)MathF.Round(MathF.Max(0f, Seconds * (1f - fraction)));
    }

    /// <summary>地图 HUD 用的剩余时间（秒）：联机且收到过服务端状态时直接取该值，否则按本地换算。</summary>
    internal int GetRemainingSecondsForDisplay()
    {
#if CLIENT
        if (WorkShiftSnapshot.HasValue && GameMain.NetworkMember is { IsClient: true })
        {
            return Math.Max(0, WorkShiftSnapshot.RemainingSeconds);
        }
#endif
        return GetRemainingSeconds(GameMain.GameSession?.RoundDuration ?? 0f);
    }

    internal void Dispose()
    {
        (service as IDisposable)?.Dispose();
        lengthSetting = null;
    }

    /// <summary>新回合开始时复位换算基准，让计时从 0 重新开始。</summary>
    internal void ResetRoundState()
    {
        baseSteps = 0f;
        baseRoundDuration = 0f;
        started = false;
    }

    /// <summary>基准时刻之后按当前时长线性推进的班次数。</summary>
    private float ComputeSteps(float roundDuration)
        => baseSteps + MathF.Max(0f, roundDuration - baseRoundDuration) / Seconds;

    /// <summary>当前步数：联机客户端采用服务端广播的状态，其余情况本地换算。</summary>
    private float ComputeCurrentSteps(float roundDuration)
    {
#if CLIENT
        if (WorkShiftSnapshot.IsActive)
        {
            return WorkShiftSnapshot.ElapsedSteps + WorkShiftSnapshot.Fraction;
        }
#endif
        Rebase(roundDuration);
        return ComputeSteps(roundDuration);
    }

    /// <summary>
    /// 维护换算基准：回合首次计时直接采用当前设置（从 0 开始）；
    /// 回合中途改时长才重建基准，保留当前班次的剩余时间，剩余量限制在 [最低剩余时间设置, 新时长] 内。
    /// </summary>
    private void Rebase(float roundDuration)
    {
        // 回合时长回退表示进入新回合，基准复位并重新计时
        if (roundDuration < baseRoundDuration)
        {
            baseSteps = 0f;
            baseRoundDuration = 0f;
            started = false;
        }

        int minutes = Minutes;

        // 本回合首次定锚：直接从 0 开始，不做剩余时间保留
        if (!started)
        {
            baseSteps = 0f;
            baseRoundDuration = 0f;
            appliedMinutes = minutes;
            started = true;
            return;
        }

        if (minutes == appliedMinutes)
        {
            return;
        }

        float oldSeconds = appliedMinutes * 60f;
        float newSeconds = minutes * 60f;

        // 改动发生时的位置（按旧时长换算）
        float elapsed = MathF.Min(
            baseSteps + MathF.Max(0f, roundDuration - baseRoundDuration) / oldSeconds, MaxSteps);
        float wholeSteps = MathF.Floor(elapsed);
        float remainingOld = oldSeconds * (1f - (elapsed - wholeSteps));

        // 不得超过新时长，也不得低于设定的最低剩余时间
        float minRemaining = MathF.Min(MinRemainingSeconds, newSeconds);
        float remaining = Math.Clamp(remainingOld, minRemaining, newSeconds);

        baseSteps = MathF.Min(wholeSteps + (1f - remaining / newSeconds), MaxSteps);
        baseRoundDuration = roundDuration;
        appliedMinutes = minutes;
    }

    /// <summary>判定该客户端能否修改：单机/服务端自身，或服务器主人（主机）。</summary>
    internal static bool IsAllowedToChange(Client? client)
    {
        if (client == null)
        {
            return true;
        }

        if (ServerOwnerProperty?.GetValue(client) is bool isOwner)
        {
            return isOwner;
        }

        // 游戏版本缺少 IsServerOwner 时退回权限判断
        return client.HasPermission(ClientPermissions.ManageSettings);
    }

    /// <summary>权威端把改动写入磁盘；纯客户端跳过，避免污染本地设置文件。</summary>
    private void SaveIfAuthority()
    {
        if (GameMain.NetworkMember is { IsClient: true })
        {
            return;
        }

        try
        {
            service?.Save();
        }
        catch (Exception e)
        {
            Plugin.DebugConsole.NewMessage("Failed to save work shift setting: " + e.Message, Color.Red);
        }
    }
}

/// <summary>数值改动（本地设置或被服务端告知）后触发回调的整型设置项。</summary>
internal sealed class WorkShiftIntSetting : IntSetting
{
    private readonly Action onChanged;
    private readonly Action onBeforeCreateUI;

    internal WorkShiftIntSetting(
        Identifier identifier, int defaultValue, LocalizedString label, Action onChanged, Action onBeforeCreateUI)
        : base(identifier, defaultValue, label)
    {
        this.onChanged = onChanged;
        this.onBeforeCreateUI = onBeforeCreateUI;
    }

#if CLIENT
    /// <summary>构建设置界面前先校正取值范围，保证输入框拿到最新的下限。</summary>
    public override void CreateUI()
    {
        onBeforeCreateUI();
        base.CreateUI();
    }

    /// <summary>更新取值范围，并同步到已构建的输入框（输入框只构建一次，之后必须手动同步）。</summary>
    internal void ApplyRange(Point range)
    {
        Range = range;
        if (NumberInput is { } input)
        {
            input.MinValueInt = range.X;
            input.MaxValueInt = range.Y;
        }
    }
#else
    /// <summary>服务端没有设置界面，只更新取值范围。</summary>
    internal void ApplyRange(Point range) => Range = range;
#endif

    public override void Set(int newValue)
    {
        base.Set(newValue);
        onChanged();
    }

    public override void ReadMessage(IReadMessage readMessage)
    {
        base.ReadMessage(readMessage);
        onChanged();
    }
}
