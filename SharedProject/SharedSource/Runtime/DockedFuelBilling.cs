using Barotrauma;
using Barotrauma.Items.Components;
using System.Collections;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>
/// 己方哨站反应堆燃料按世界步结算：巡回内冻结物理消耗，回合结束时按步数扣减 DLC 的 reactorfuel 资源。
/// 走资源层而不是直接改燃料棒条件，扣减才能随 ResourceManager 存档并同步给客户端。
/// 乙醇发电机只冻结物理消耗，扣减由 DLC 的 <c>ethanol -1/步</c> 生成器负责，避免重复扣。
/// 仅在权威端执行；离线（哨站未加载）与非己方哨站不介入。
/// </summary>
internal static partial class PluginCore
{
    /// <summary>处于冻结状态的乙醇瓶（条件值下降会被拦截）。</summary>
    private static readonly HashSet<Item> frozenBottles = new();

    /// <summary>己方哨站 / 设备缓存的刷新计时。</summary>
    private static float cacheTimer;

    private static bool cachedIsOwnOutpost;

    /// <summary>哨站本体 + 其扩展模块（对接的 Submarine），定期刷新。</summary>
    private static HashSet<Submarine> cachedOutpostSubs = new();

    private static List<Item> cachedReactorItems = new();

    /// <summary>哨站资源结算用的反射句柄：ResourceManager、TryGetResource、Resource.Amount。</summary>
    private static PropertyInfo? fuelResourceManagerProperty;

    private static MethodInfo? fuelTryGetResourceMethod;

    private static PropertyInfo? fuelAmountProperty;

    private static MethodInfo? fuelServerWriteResourcesMethod;

    /// <summary>只有收集到可用句柄才置位，DLC 晚于插件加载时会重试。</summary>
    private static bool resourceReflectionResolved;

    /// <summary>DLC 中 GetPersistentOutpostData 与 IsPlayerOwned 的反射句柄。</summary>
    private readonly record struct OwnOutpostProbe(MethodInfo Get, PropertyInfo Owned);

    /// <summary>所有同名 PersistentOutpostData 类型的探测句柄（客户端 / 服务端 DLC 各有一份）。</summary>
    private static readonly List<OwnOutpostProbe> ownOutpostProbes = new();

    private static bool IsFuelBillingEnabled => Plugin.Config?.FuelBillingEnabled == true;

    internal static void TickFuelBilling(float deltaTime)
    {
        if (!IsAuthority)
        {
            return;
        }

        cacheTimer -= deltaTime;
        if (cacheTimer <= 0f)
        {
            RefreshCache();
            cacheTimer = Tuning.OutpostCacheInterval;
        }

        if (!IsFuelBillingEnabled || Level.Loaded?.StartOutpost is not { } || !cachedIsOwnOutpost)
        {
            frozenBottles.Clear();
        }
    }

    /// <summary>
    /// 回合结束时的批量结算：按世界步数一次扣完。
    /// 由 <see cref="WorkShiftExtraStepPatch"/> 在 <c>Map.ProgressWorld</c> 里调用，
    /// steps 已按原版规则取整（整班计数、最少 1 步）。
    /// </summary>
    internal static void SettleRound(int steps)
    {
        try
        {
            if (!IsAuthority || steps <= 0 || Level.Loaded?.StartOutpost is null || !IsFuelBillingEnabled)
            {
                return;
            }

            RefreshCache();
            if (!cachedIsOwnOutpost)
            {
                return;
            }

            // 系数固定乘算，不再区分潜艇是否对接
            ChargeOnce(steps, Plugin.Config!.FuelCompensation);
        }
        catch (Exception e)
        {
            LogError("Outpost fuel settlement failed: " + e.Message);
        }
    }

    /// <summary>反应堆是否应冻结燃料消耗。</summary>
    internal static bool ShouldFreeze(Item item)
    {
        if (!IsFuelBillingEnabled || Level.Loaded?.StartOutpost is not { } outpost || !cachedIsOwnOutpost)
        {
            return false;
        }

        // 哨站自身设备（含扩展模块）：只要哨站加载且为己方，就冻结
        if (item.Submarine is { } sub && cachedOutpostSubs.Contains(sub))
        {
            return true;
        }

        // 玩家潜艇：仅在对接己方哨站时冻结
        return Submarine.MainSub is { } main && item.Submarine == main && IsDockedTo(outpost);
    }

    /// <summary>乙醇瓶条件值下降是否应被拦截（冻结期间不允许自然消耗）。</summary>
    internal static bool ShouldSuppressConditionWrite(Item item, float value)
        => value < item.Condition && frozenBottles.Contains(item);

    /// <summary>本回合开始或回合结束时重置结算锚点。</summary>
    internal static void ResetFuelBillingState()
    {
        frozenBottles.Clear();
        cacheTimer = 0f;
        WorkShiftTicker.Reset();
    }

    /// <summary>玩家潜艇是否与哨站对接。</summary>
    private static bool IsDockedTo(Submarine outpost)
        => Submarine.MainSub is { } main && (main == outpost || main.GetConnectedSubs().Contains(outpost));

    /// <summary>
    /// 结算一次：按「每个反应堆每步固定比例」扣减 DLC 的 reactorfuel 资源。
    /// 走资源层而非直接改物品条件，是为了让扣减随 ResourceManager 一起存档并同步给客户端。
    /// </summary>
    private static void ChargeOnce(int steps, float multiplier)
    {
        int reactors = cachedReactorItems.Count;
        float fuelUnits = Tuning.ReactorFractionPerStep * reactors * steps * multiplier;

        if (!TryDeductReactorFuel(fuelUnits))
        {
            LogError("Outpost fuel settlement skipped: reactorfuel resource unavailable.");
            return;
        }

        Log($"Outpost fuel charged: steps={steps} reactors={reactors} units={fuelUnits:0.00}");
    }

    /// <summary>从当前己方哨站的资源里扣减燃料，并同步给客户端。</summary>
    private static bool TryDeductReactorFuel(float fuelUnits)
    {
        ResolveResourceReflection();
        if (fuelResourceManagerProperty is null
            || fuelTryGetResourceMethod is null
            || fuelAmountProperty is null
            || !TryGetOwnOutpostData(out object? data))
        {
            return false;
        }

        try
        {
            if (fuelResourceManagerProperty.GetValue(data) is not { } manager)
            {
                return false;
            }

            object?[] args = { Ids.ReactorFuel, null };
            if (fuelTryGetResourceMethod.Invoke(manager, args) is not true || args[1] is not { } resource)
            {
                return false;
            }

            float before = fuelAmountProperty.GetValue(resource) is float amount ? amount : 0f;
            fuelAmountProperty.SetValue(resource, Math.Max(0f, before - fuelUnits));

            // 单机没有网络服务，同步失败不影响结算本身
            try
            {
                fuelServerWriteResourcesMethod?.Invoke(data, new object[] { false });
            }
            catch
            {
                // 忽略：资源已落盘，界面会在下次刷新时取到新值
            }

            return true;
        }
        catch (Exception e)
        {
            LogError("Failed to deduct outpost fuel: " + e.Message);
            return false;
        }
    }

    private static void RefreshCache()
    {
        cachedReactorItems = new List<Item>();
        frozenBottles.Clear();
        cachedIsOwnOutpost = false;
        cachedOutpostSubs.Clear();

        if (Level.Loaded?.StartOutpost is not { } outpost)
        {
            return;
        }

        cachedIsOwnOutpost = ResolveOwnOutpost();
        if (!cachedIsOwnOutpost || !IsFuelBillingEnabled)
        {
            cachedOutpostSubs.Clear();
            return;
        }

        // 哨站的扩展模块也是独立 Submarine，只比对 outpost 会漏掉模块里的反应堆。
        // 但 GetConnectedSubs() 会把对接上来的玩家潜艇也算进来，必须按类型过滤掉，
        // 否则玩家自己的燃料棒也会被当成哨站消耗每班次扣一份。
        HashSet<Submarine> outpostSubs = new() { outpost };
        foreach (Submarine connected in outpost.GetConnectedSubs())
        {
            if (connected.Info.Type is SubmarineType.Outpost or SubmarineType.OutpostModule)
            {
                outpostSubs.Add(connected);
            }
        }

        cachedOutpostSubs = outpostSubs;

        foreach (Item item in Item.ItemList)
        {
            if (item.Submarine is not { } sub || !outpostSubs.Contains(sub))
            {
                continue;
            }

            if (item.GetComponent<Reactor>() != null)
            {
                cachedReactorItems.Add(item);
            }
            else if (IsEthanolGenerator(item) && item.OwnInventory?.AllItems.FirstOrDefault() is { } bottle)
            {
                frozenBottles.Add(bottle);
            }
        }
    }

    /// <summary>乙醇发电机：优先按 prefab 标识，兜底按“带电力容器且装着乙醇”识别。</summary>
    private static bool IsEthanolGenerator(Item item)
    {
        if (item.Prefab.Identifier == Ids.EthanolGenerator)
        {
            return true;
        }

        if (item.GetComponent<PowerContainer>() == null || item.OwnInventory?.AllItems is not { } contained)
        {
            return false;
        }

        return contained.Any(it => it.Prefab.Identifier == Ids.Ethanol || it.HasTag(Ids.Ethanol));
    }

    /// <summary>收集 DLC 哨站数据的反射句柄。</summary>
    private static void ResolveReflection()
    {
        if (ownOutpostProbes.Count > 0)
        {
            return;
        }

        ownOutpostProbes.Clear();

        foreach (Type type in AllTypes())
        {
            if (type.FullName != TypeNames.PersistentOutpostData)
            {
                continue;
            }

            MethodInfo? get = type.GetMethod(
                "GetPersistentOutpostData", BindingFlags.Public | BindingFlags.Static,
                null, new[] { typeof(Location) }, null);
            PropertyInfo? owned = type.GetProperty("IsPlayerOwned", BindingFlags.Public | BindingFlags.Instance);

            if (get is not null && owned is not null && get.ReturnType == type)
            {
                ownOutpostProbes.Add(new OwnOutpostProbe(get, owned));
            }
        }
    }

    /// <summary>从哨站数据类型继续解析资源管理器与资源读写成员。</summary>
    private static void ResolveResourceReflection()
    {
        ResolveReflection();

        if (resourceReflectionResolved || ownOutpostProbes.Count == 0)
        {
            return;
        }

        Type outpostType = ownOutpostProbes[0].Get.ReturnType;

        fuelResourceManagerProperty = outpostType.GetProperty(
            "ResourceManager", BindingFlags.Public | BindingFlags.Instance);
        fuelServerWriteResourcesMethod = outpostType.GetMethod(
            "ServerWriteResources", BindingFlags.Public | BindingFlags.Instance,
            null, new[] { typeof(bool) }, null);

        if (fuelResourceManagerProperty is null)
        {
            return;
        }

        Type managerType = fuelResourceManagerProperty.PropertyType;

        // TryGetResource 可能有多重载，按参数形态挑「(标识符, out 资源)」那一个
        fuelTryGetResourceMethod = managerType
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .FirstOrDefault(m =>
            {
                ParameterInfo[] parameters = m.GetParameters();
                return m.Name == "TryGetResource"
                       && parameters.Length == 2
                       && parameters[1].ParameterType.IsByRef
                       && parameters[1].ParameterType.GetElementType() is { } element
                       && element.Name == "Resource";
            });

        if (fuelTryGetResourceMethod?.GetParameters() is { Length: 2 } parameters)
        {
            Type? resourceType = parameters[1].ParameterType.GetElementType();
            fuelAmountProperty = resourceType?.GetProperty("Amount", BindingFlags.Public | BindingFlags.Instance);
        }

        resourceReflectionResolved = fuelTryGetResourceMethod is not null && fuelAmountProperty is not null;
    }

    /// <summary>取当前己方哨站的数据对象；客户端 / 服务端两份 DLC 类型都试一遍。</summary>
    private static bool TryGetOwnOutpostData(out object? data)
    {
        data = null;

        ResolveReflection();
        if (ownOutpostProbes.Count == 0 || CurrentLocation is not { } location)
        {
            return false;
        }

        foreach (OwnOutpostProbe probe in ownOutpostProbes)
        {
            try
            {
                data = probe.Get.Invoke(null, new object[] { location });
                if (data is not null)
                {
                    return true;
                }
            }
            catch (Exception e)
            {
                LogError("Outpost data lookup failed: " + e.Message);
            }
        }

        return false;
    }

    /// <summary>当前哨站是否归玩家所有：优先关卡起始地点，其次战役当前地点。</summary>
    private static bool ResolveOwnOutpost()
    {
        ResolveReflection();

        if (ownOutpostProbes.Count == 0 || CurrentLocation is not { } location)
        {
            return false;
        }

        foreach (OwnOutpostProbe probe in ownOutpostProbes)
        {
            try
            {
                object? data = probe.Get.Invoke(null, new object[] { location });
                if (data is not null && probe.Owned.GetValue(data) is true)
                {
                    return true;
                }
            }
            catch (Exception e)
            {
                LogError("Own outpost check failed: " + e.Message);
            }
        }

        return false;
    }

    private static Location? CurrentLocation
        => Level.Loaded?.StartLocation ?? GameMain.GameSession?.Campaign?.CurrentLocation;
}
