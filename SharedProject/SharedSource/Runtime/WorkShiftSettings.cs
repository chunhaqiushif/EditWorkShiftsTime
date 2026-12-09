using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>
/// 工作班次设置组：时长、燃料结算、补偿倍率、船员生成、研究结算。
/// 原版 <see cref="CampaignMode"/> 以 10 分钟为一班次（常量 WorldStepLengthMinutes），此处改为可配置。
/// </summary>
internal sealed class WorkShiftSettings
{
    private const int DefaultMinutes = PluginCore.Tuning.Shift.DefaultMinutes;

    /// <summary>Client.IsServerOwner 在部分引用程序集中不存在，运行时按需反射。</summary>
    private static readonly PropertyInfo? ServerOwnerProperty = typeof(Client).GetProperty("IsServerOwner");

    private readonly ISettingsService? service;

    private WorkShiftIntSetting? lengthSetting;

    private WorkShiftBoolSetting? billingSetting;

    private WorkShiftFloatSetting? compensationSetting;

    private WorkShiftBoolSetting? crewInSubSetting;

    private WorkShiftBoolSetting? researchPerShiftSetting;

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

    internal WorkShiftSettings(ISettingsService? service) => this.service = service;

    /// <summary>设置服务，自绘界面用于挂 OverrideUI。</summary>
    internal ISettingsService? Service => service;

    /// <summary>当前生效的班次长度（分钟），限制在允许范围内。</summary>
    internal int Minutes => Math.Clamp(
        lengthSetting?.Value ?? DefaultMinutes, EffectiveMinMinutes, PluginCore.Tuning.Shift.MaxMinutes);

    /// <summary>当前生效的班次长度（秒）。</summary>
    internal float Seconds => Minutes * 60f;

    /// <summary>停靠燃料按班次结算是否开启。</summary>
    internal bool FuelBillingEnabled => billingSetting?.Value ?? false;

    /// <summary>船员是否生成在潜艇内。</summary>
    internal bool CrewSpawnsInSub => crewInSubSetting?.Value ?? false;

    /// <summary>研究进度是否按工作班次结算。</summary>
    internal bool ResearchBilledPerShift => researchPerShiftSetting?.Value ?? false;

    /// <summary>潜艇消耗补偿倍率（仅对接期间生效）。</summary>
    internal float FuelCompensation => Math.Clamp(
        compensationSetting?.Value ?? PluginCore.Tuning.Compensation.Default,
        PluginCore.Tuning.Compensation.Min,
        PluginCore.Tuning.Compensation.Max);

    /// <summary>停靠燃料开关的待应用值。</summary>
    internal bool BillingPending => billingSetting?.PendingValue ?? false;

    /// <summary>研究按班次结算开关的待应用值。</summary>
    internal bool ResearchPending => researchPerShiftSetting?.PendingValue ?? false;

    /// <summary>补偿倍率的待应用值。</summary>
    internal float CompensationPending
        => compensationSetting?.PendingValue ?? PluginCore.Tuning.Compensation.Default;

    /// <summary>是否处于巡回（回合）进行中；为真时研究、燃料开关不允许修改。</summary>
    internal static bool IsRoundRunning => GameMain.GameSession is { IsRunning: true };

    /// <summary>当前允许的最短班次长度：启用作弊时可降到 1 分钟。</summary>
    private static int EffectiveMinMinutes
        => PluginCore.CheatsEnabled
            ? PluginCore.Tuning.Shift.CheatMinMinutes
            : PluginCore.Tuning.Shift.MinMinutes;

    /// <summary>按标识取已注册的设置项。</summary>
    internal ISetting? Find(Identifier id)
    {
        if (lengthSetting?.Identifier == id) { return lengthSetting; }
        if (billingSetting?.Identifier == id) { return billingSetting; }
        if (compensationSetting?.Identifier == id) { return compensationSetting; }
        if (crewInSubSetting?.Identifier == id) { return crewInSubSetting; }
        if (researchPerShiftSetting?.Identifier == id) { return researchPerShiftSetting; }
        return null;
    }

    /// <summary>按请求写入三个「巡回中锁定」的设置（服务端调用，倍率按范围夹紧）。</summary>
    internal void ApplyLockedSettings(bool fuelBilling, bool researchPerShift, float compensation)
    {
        billingSetting?.Set(fuelBilling);
        researchPerShiftSetting?.Set(researchPerShift);
        compensationSetting?.Set(Math.Clamp(
            compensation, PluginCore.Tuning.Compensation.Min, PluginCore.Tuning.Compensation.Max));
    }

    /// <summary>把三个被锁定设置上的待应用值退回已生效值（客户端收到拒绝后调用）。</summary>
    internal void RevertLockedSettings()
    {
        billingSetting?.Revert();
        researchPerShiftSetting?.Revert();
        compensationSetting?.Revert();
    }

    internal void Register()
    {
        if (service == null)
        {
            PluginCore.LogError("Settings service unavailable; using the default 10-minute work shift.");
            return;
        }

        lengthSetting = AddIntSetting(
            PluginCore.SettingIds.Length,
            DefaultMinutes,
            "workshift.lengthminutes",
            EffectiveMinMinutes,
            PluginCore.Tuning.Shift.MaxMinutes);

        billingSetting = AddBoolSetting(
            PluginCore.SettingIds.FuelBilling, false, "workshift.fuelbilling", lockDuringRound: true);
        crewInSubSetting = AddBoolSetting(
            PluginCore.SettingIds.CrewInSub, false, "workshift.crewinsub");
        researchPerShiftSetting = AddBoolSetting(
            PluginCore.SettingIds.ResearchPerShift, false, "workshift.researchpershift", lockDuringRound: true);
        compensationSetting = AddFloatSetting(
            PluginCore.SettingIds.Compensation,
            PluginCore.Tuning.Compensation.Default,
            "workshift.fuelcompensation",
            lockDuringRound: true);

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
            Point range = new(min, PluginCore.Tuning.Shift.MaxMinutes);
            if (lengthSetting.Range != range)
            {
                lengthSetting.ApplyRange(range);
            }

            if (lengthSetting.Value < min)
            {
                lengthSetting.ClampLocally(min);
            }
        }
        finally
        {
            enforcingMin = false;
        }
    }

    /// <summary>打印当前工作班次时长，相同数值不重复输出。</summary>
    internal void LogLength()
    {
        int minutes = Minutes;
        if (minutes == loggedMinutes)
        {
            return;
        }

        loggedMinutes = minutes;
        PluginCore.Log(WorkShiftText.Format("workshift.log.duration", ("[minutes]", minutes.ToString())));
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

        return MathF.Min(steps, PluginCore.Tuning.MaxWorldSteps);
    }

    /// <summary>
    /// 回合推进步数，与原版一致：只计整班，不足一班的零头舍去；最少 1 班，最多单回合上限。
    /// </summary>
    internal int GetRoundSteps(float roundDuration)
    {
        Rebase(roundDuration);
        float steps = MathF.Min(ComputeSteps(roundDuration), PluginCore.Tuning.MaxWorldSteps);
        return Math.Clamp((int)MathF.Floor(steps), 1, (int)PluginCore.Tuning.MaxWorldSteps);
    }

    /// <summary>当前班次的剩余时间（秒）。</summary>
    internal int GetRemainingSeconds(float roundDuration)
    {
        if (PluginCore.IsSnapshotActive)
        {
            return Math.Max(0, PluginCore.RemainingSeconds);
        }

        Rebase(roundDuration);

        float steps = MathF.Min(ComputeSteps(roundDuration), PluginCore.Tuning.MaxWorldSteps);
        float fraction = steps - MathF.Floor(steps);

        return (int)MathF.Round(MathF.Max(0f, Seconds * (1f - fraction)));
    }

    /// <summary>地图 HUD 用的剩余时间（秒）：联机且收到过服务端状态时直接取该值，否则按本地换算。</summary>
    internal int GetRemainingSecondsForDisplay()
    {
        if (PluginCore.IsSnapshotActive && GameMain.NetworkMember is { IsClient: true })
        {
            return Math.Max(0, PluginCore.RemainingSeconds);
        }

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

    /// <summary>布尔设置：值变动后落盘；lockDuringRound 为真时仅巡回开始前可改。</summary>
    private WorkShiftBoolSetting AddBoolSetting(
        Identifier id, bool defaultValue, string textKey, bool lockDuringRound = false)
    {
        WorkShiftBoolSetting setting = new(
            id, defaultValue, TextManager.Get(textKey), OnBillingChanged, lockDuringRound)
        {
            ShowInUI = false,
            ToolTip = TextManager.Get(textKey + ".tooltip"),
            SyncMode = SettingSyncMode.ServerAuthority,
            IsAllowedToSet = (setting, client) => IsAllowedToChange(client) && (!lockDuringRound || !IsRoundRunning),
        };

        service!.RegisterSetting(setting);
        return setting;
    }

    /// <summary>浮点设置：倍率限制在 1.0–2.0，步进 0.1；lockDuringRound 为真时仅巡回开始前可改。</summary>
    private WorkShiftFloatSetting AddFloatSetting(
        Identifier id, float defaultValue, string textKey, bool lockDuringRound = false)
    {
        WorkShiftFloatSetting setting = new(
            id, defaultValue, TextManager.Get(textKey), OnCompensationChanged, lockDuringRound)
        {
            ShowInUI = false,
            ToolTip = TextManager.Get(textKey + ".tooltip"),
            Range = new Vector2(PluginCore.Tuning.Compensation.Min, PluginCore.Tuning.Compensation.Max),
            StepValue = PluginCore.Tuning.Compensation.Step,
            LabelFunc = value => value.ToString("0.00"),
            SyncMode = SettingSyncMode.ServerAuthority,
            IsAllowedToSet = (setting, client) => IsAllowedToChange(client) && (!lockDuringRound || !IsRoundRunning),
        };

        service!.RegisterSetting(setting);
        return setting;
    }

    private WorkShiftIntSetting AddIntSetting(Identifier id, int defaultValue, string textKey, int min, int max)
    {
        WorkShiftIntSetting setting = new(
            id, defaultValue, TextManager.Get(textKey), OnLengthChanged)
        {
            ShowInUI = false,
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
        ResetRoundState();
    }

    /// <summary>停靠燃料开关变动后写入磁盘，并重置结算锚点。</summary>
    private void OnBillingChanged()
    {
        ResetRoundState();
        SaveIfAuthority();
    }

    /// <summary>补偿倍率变动后写入磁盘。</summary>
    private void OnCompensationChanged() => SaveIfAuthority();

    /// <summary>基准时刻之后按当前时长线性推进的班次数。</summary>
    private float ComputeSteps(float roundDuration)
        => baseSteps + MathF.Max(0f, roundDuration - baseRoundDuration) / Seconds;

    /// <summary>当前步数：联机客户端采用服务端广播的状态，其余情况本地换算。</summary>
    private float ComputeCurrentSteps(float roundDuration)
    {
        if (PluginCore.IsSnapshotActive)
        {
            return PluginCore.ElapsedSteps + PluginCore.ShiftFraction;
        }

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
            baseSteps + MathF.Max(0f, roundDuration - baseRoundDuration) / oldSeconds,
            PluginCore.Tuning.MaxWorldSteps);
        float wholeSteps = MathF.Floor(elapsed);
        float remainingOld = oldSeconds * (1f - (elapsed - wholeSteps));

        // 不得超过新时长，也不得低于设定的最低剩余时间
        float minRemaining = MathF.Min(PluginCore.Tuning.ShiftChange.MinRemainingSeconds, newSeconds);
        float remaining = Math.Clamp(remainingOld, minRemaining, newSeconds);

        baseSteps = MathF.Min(wholeSteps + (1f - remaining / newSeconds), PluginCore.Tuning.MaxWorldSteps);
        baseRoundDuration = roundDuration;
        appliedMinutes = minutes;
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
            PluginCore.LogError("Failed to save work shift setting: " + e.Message);
        }
    }
}
