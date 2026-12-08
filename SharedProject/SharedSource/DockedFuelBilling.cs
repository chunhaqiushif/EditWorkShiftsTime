using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>
/// 己方哨站燃料改为按工作班次结算：对接期间冻结物理消耗，每班次按基础比例扣实物。
/// 仅在权威端执行；离线（哨站未加载）与非己方哨站不介入。
/// </summary>
internal static class DockedFuelBilling
{
    /// <summary>反应堆每班次扣除一根燃料棒的 1/5。</summary>
    private const float ReactorFractionPerShift = 0.2f;

    /// <summary>乙醇发电机每班次扣除一瓶。</summary>
    private const float EthanolFractionPerShift = 1f;

    /// <summary>只在权威端结算，避免客户端重复扣减。</summary>
#if SERVER
    private static bool IsAuthority => true;
#else
    private static bool IsAuthority => GameMain.Client == null;
#endif

    private static readonly Identifier EthanolGeneratorId = "ethanolpowergenerator".ToIdentifier();

    private static readonly Identifier EthanolItemId = "ethanol".ToIdentifier();

    private static readonly Identifier ReactorFuelId = "reactorfuel".ToIdentifier();

    private static readonly Identifier EthanolId = "ethanol".ToIdentifier();

    /// <summary>处于冻结状态的乙醇瓶（条件值下降会被拦截）。</summary>
    private static readonly HashSet<Item> frozenBottles = new();

    /// <summary>结算写入条件值时临时放行。</summary>
    private static bool allowConditionWrite;

    /// <summary>最近一次已结算的班次序号，防止同一班次重复扣减。</summary>
    private static int lastChargedShift = -1;

    /// <summary>最近一次已结算的班次序号，防止同一班次重复扣减。</summary>

    /// <summary>己方哨站 / 设备缓存的刷新计时。</summary>
    private static float cacheTimer;

    private static bool cachedIsOwnOutpost;

    private static List<Item> cachedReactorItems = new();

    private static List<Item> cachedGeneratorItems = new();

    private static Type? outpostDataType;

    private static MethodInfo? getOutpostDataMethod;

    private static PropertyInfo? isPlayerOwnedProperty;

    private static bool reflectionResolved;

    internal static void Tick(float deltaTime)
    {
        if (!IsAuthority)
        {
            return;
        }

        cacheTimer -= deltaTime;
        if (cacheTimer <= 0f)
        {
            RefreshCache();
            cacheTimer = 1f;
        }

        if (!IsEnabled || Level.Loaded?.StartOutpost is not { } outpost || !cachedIsOwnOutpost)
        {
            ClearFreeze();
        }
    }

    /// <summary>订阅班次派发：先退订再订阅，重复初始化不会造成重复结算。</summary>
    internal static void Register()
    {
        WorkShiftTicker.ShiftCompleted -= OnShiftCompleted;
        WorkShiftTicker.ShiftCompleted += OnShiftCompleted;
    }

    private static void OnShiftCompleted(int shiftIndex)
    {
        if (!IsAuthority || !IsEnabled || Level.Loaded?.StartOutpost is not { } outpost)
        {
            return;
        }

        // 同一班次只结算一次，防止重复订阅或多端各派发一次
        if (shiftIndex <= lastChargedShift)
        {
            return;
        }

        RefreshCache();
        if (!cachedIsOwnOutpost)
        {
            return;
        }

        lastChargedShift = shiftIndex;
        float multiplier = IsDockedTo(outpost) ? Plugin.Config!.FuelCompensation : 1f;
        ChargeOnce(multiplier);
    }

    /// <summary>反应堆是否应冻结燃料消耗。</summary>
    internal static bool ShouldFreeze(Item item)
    {
        if (!IsEnabled || Level.Loaded?.StartOutpost is not { } outpost || !cachedIsOwnOutpost)
        {
            return false;
        }

        // 哨站自身设备：只要哨站加载且为己方，就冻结（消耗改由班次结算）
        if (item.Submarine == outpost)
        {
            return true;
        }

        // 潜艇设备：仅在对接己方哨站时冻结
        return IsDockedTo(outpost) && Submarine.MainSub is { } main && item.Submarine == main;
    }

    /// <summary>乙醇瓶条件值下降是否应被拦截（冻结期间不允许自然消耗）。</summary>
    internal static bool ShouldSuppressConditionWrite(Item item, float value)
        => !allowConditionWrite && value < item.Condition && frozenBottles.Contains(item);

    /// <summary>本回合开始或回合结束时重置结算锚点。</summary>
    internal static void ResetRoundState()
    {
        lastChargedShift = -1;
        ClearFreeze();
        cacheTimer = 0f;
        WorkShiftTicker.Reset();
    }

    private static bool IsEnabled => Plugin.Config?.FuelBillingEnabled == true;

    private static bool IsDockedTo(Submarine outpost)
        => Submarine.MainSub is { } main && (main == outpost || main.GetConnectedSubs().Contains(outpost));

    /// <summary>结算一次：反应堆按槽位顺序扣燃料棒，乙醇逐台扣瓶装量。</summary>
    private static void ChargeOnce(float multiplier)
    {
        foreach (Item reactor in cachedReactorItems)
        {
            ChargeFuelRods(reactor, ReactorFractionPerShift * multiplier);
        }

        foreach (Item generator in cachedGeneratorItems)
        {
            if (generator.OwnInventory?.AllItems.FirstOrDefault() is not { } bottle)
            {
                continue;
            }

            float capacity = bottle.MaxCondition;
            if (capacity <= 0f)
            {
                continue;
            }

            float available = Math.Clamp(bottle.Condition, 0f, capacity);
            float take = Math.Min(EthanolFractionPerShift * multiplier * capacity, available);

            allowConditionWrite = true;
            try
            {
                bottle.Condition -= take;
            }
            finally
            {
                allowConditionWrite = false;
            }
        }

        Plugin.DebugConsole.NewMessage(
            $"[WorkShift] charge: reactors={cachedReactorItems.Count} generators={cachedGeneratorItems.Count} " +
            $"multiplier={multiplier:0.00}",
            Color.White);

        Plugin.DebugConsole.NewMessage(
            $"[WorkShift] charge: reactors={cachedReactorItems.Count} generators={cachedGeneratorItems.Count} " +
            $"multiplier={multiplier:0.00}",
            Color.White);

        if (cachedReactorItems.Count > 0 && ReactorFractionPerShift > 0f)
        {
            OutpostEconomyLog.Report(ReactorFuelId, -ReactorFractionPerShift * multiplier, "workshift.log.reactorfuel");
        }

        if (cachedGeneratorItems.Count > 0)
        {
            OutpostEconomyLog.Report(EthanolId, -EthanolFractionPerShift * multiplier, "workshift.log.ethanol");
        }

        // 结算后让已打开的管理界面重建事件列表，否则要等回合切换才刷新
        OutpostEconomyLog.RefreshManagementUI();
    }

    /// <summary>按“占整根的比例”逐根扣减，不足则耗尽当前根并继续下一根。</summary>
    private static void ChargeFuelRods(Item reactor, float fraction)
    {
        if (fraction <= 0f || reactor.OwnInventory?.AllItems is not { } rods)
        {
            return;
        }

        float remaining = fraction;
        foreach (Item rod in rods.Where(r => r.HasTag(Tags.ReactorFuel)))
        {
            if (remaining <= 0f)
            {
                break;
            }

            if (rod.MaxCondition <= 0f)
            {
                continue;
            }

            float available = Math.Clamp(rod.Condition / rod.MaxCondition, 0f, 1f);
            float take = Math.Min(remaining, available);
            if (take <= 0f)
            {
                continue;
            }

            rod.Condition -= take * rod.MaxCondition;
            remaining -= take;
        }
    }

    private static void ClearFreeze()
    {
        frozenBottles.Clear();
    }

    private static void RefreshCache()
    {
        cachedReactorItems = new List<Item>();
        cachedGeneratorItems = new List<Item>();
        frozenBottles.Clear();
        cachedIsOwnOutpost = false;

        if (Level.Loaded?.StartOutpost is not { } outpost)
        {
            return;
        }

        cachedIsOwnOutpost = ResolveOwnOutpost();
        if (!cachedIsOwnOutpost || !IsEnabled)
        {
            return;
        }

        foreach (Item item in Item.ItemList)
        {
            if (item.Submarine != outpost)
            {
                continue;
            }

            if (item.GetComponent<Reactor>() != null)
            {
                cachedReactorItems.Add(item);
            }
            else if (IsEthanolGenerator(item))
            {
                cachedGeneratorItems.Add(item);
                if (item.OwnInventory?.AllItems.FirstOrDefault() is { } bottle)
                {
                    frozenBottles.Add(bottle);
                }
            }
        }
    }

    /// <summary>乙醇发电机：优先按 prefab 标识，兜底按“带电力容器且装着乙醇”识别。</summary>
    private static bool IsEthanolGenerator(Item item)
    {
        if (item.Prefab.Identifier == EthanolGeneratorId)
        {
            return true;
        }

        if (item.GetComponent<PowerContainer>() == null || item.OwnInventory?.AllItems is not { } contained)
        {
            return false;
        }

        return contained.Any(it => it.Prefab.Identifier == EthanolItemId || it.HasTag(EthanolItemId));
    }

    /// <summary>DLC 的 PersistentOutpostData.IsPlayerOwned 只能反射读取。</summary>
    private static bool ResolveOwnOutpost()
    {
        if (!reflectionResolved)
        {
            reflectionResolved = true;
            outpostDataType = AppDomain.CurrentDomain.GetAssemblies()
                .SelectMany(SafeGetTypes)
                .FirstOrDefault(t => t.Name == "PersistentOutpostData");
            getOutpostDataMethod = outpostDataType?.GetMethod(
                "GetPersistentOutpostData", BindingFlags.Public | BindingFlags.Static);
            isPlayerOwnedProperty = outpostDataType?.GetProperty(
                "IsPlayerOwned", BindingFlags.Public | BindingFlags.Instance);
        }

        if (getOutpostDataMethod is null || isPlayerOwnedProperty is null)
        {
            return false;
        }

        if (GameMain.GameSession?.Campaign is not { } campaign || campaign.CurrentLocation is not { } location)
        {
            return false;
        }

        try
        {
            object? data = getOutpostDataMethod.Invoke(null, new object[] { location });
            return data is not null && isPlayerOwnedProperty.GetValue(data) is true;
        }
        catch (Exception e)
        {
            Plugin.DebugConsole.NewMessage("Own outpost check failed: " + e.Message, Color.Red);
            return false;
        }
    }

    private static IEnumerable<Type> SafeGetTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch
        {
            return Array.Empty<Type>();
        }
    }
}
