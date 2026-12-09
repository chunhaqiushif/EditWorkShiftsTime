using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>
/// 己方哨站反应堆燃料按世界步结算：巡回内冻结物理消耗，回合结束时按步数扣减 DLC 的 reactorfuel 资源。
/// 走资源层而不是直接改燃料棒条件，扣减才能随 ResourceManager 存档并同步给客户端。
/// 乙醇发电机只冻结物理消耗，扣减由 DLC 的 <c>ethanol -1/步</c> 生成器负责，避免重复扣。
/// 仅在权威端执行；离线（哨站未加载）与非己方哨站不介入。
/// </summary>
internal static class DockedFuelBilling
{
    /// <summary>反应堆每个世界步扣除一根燃料棒的 1/5。</summary>
    private const float ReactorFractionPerStep = 0.2f;

    /// <summary>只在权威端结算，避免客户端重复扣减。</summary>
#if SERVER
    private static bool IsAuthority => true;
#else
    private static bool IsAuthority => GameMain.Client == null;
#endif

    private static readonly Identifier EthanolGeneratorId = "ethanolpowergenerator".ToIdentifier();

    private static readonly Identifier EthanolItemId = "ethanol".ToIdentifier();

    /// <summary>DLC 中代表哨站燃料的合并资源。</summary>
    private static readonly Identifier ReactorFuelId = "reactorfuel".ToIdentifier();

    /// <summary>处于冻结状态的乙醇瓶（条件值下降会被拦截）。</summary>
    private static readonly HashSet<Item> frozenBottles = new();

    /// <summary>己方哨站 / 设备缓存的刷新计时。</summary>
    private static float cacheTimer;

    private static bool cachedIsOwnOutpost;

    /// <summary>哨站本体 + 其扩展模块（对接的 Submarine），每秒刷新一次。</summary>
    private static HashSet<Submarine> cachedOutpostSubs = new();

    private static List<Item> cachedReactorItems = new();

    private static List<Item> cachedGeneratorItems = new();

    /// <summary>已提示过的跳过原因。</summary>
    private static readonly HashSet<string> reportedSkips = new();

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

    /// <summary>
    /// 回合结束时的批量结算：按世界步数一次扣完。
    /// 由 <see cref="WorkShiftExtraStepPatch"/> 在 <c>Map.ProgressWorld</c> 里调用，
    /// steps 已按原版规则取整（整班计数、最少 1 步）。
    /// </summary>
    internal static void SettleRound(int steps)
    {
        if (!IsAuthority || steps <= 0 || Level.Loaded?.StartOutpost is null)
        {
            return;
        }

        if (!IsEnabled)
        {
            ReportSkip("fuel billing disabled", steps);
            return;
        }

        RefreshCache();
        if (!cachedIsOwnOutpost)
        {
            ReportSkip("outpost not player owned", steps);
            return;
        }

        // 系数固定乘算，不再区分潜艇是否对接
        ChargeOnce(steps, Plugin.Config!.FuelCompensation);
    }

    /// <summary>同一种跳过原因只提示一次，避免刷屏又能定位问题。</summary>
    private static void ReportSkip(string reason, int steps)
    {
        if (!reportedSkips.Add(reason))
        {
            return;
        }

        Plugin.DebugConsole.NewMessage(
            $"[WorkShift] fuel settlement skipped: {reason} (steps={steps})", Color.Yellow);
    }

    /// <summary>反应堆是否应冻结燃料消耗。</summary>
    internal static bool ShouldFreeze(Item item)
    {
        if (!IsEnabled || Level.Loaded?.StartOutpost is not { } outpost || !cachedIsOwnOutpost)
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

    /// <summary>玩家潜艇是否与哨站对接。</summary>
    private static bool IsDockedTo(Submarine outpost)
        => Submarine.MainSub is { } main && (main == outpost || main.GetConnectedSubs().Contains(outpost));

    /// <summary>乙醇瓶条件值下降是否应被拦截（冻结期间不允许自然消耗）。</summary>
    internal static bool ShouldSuppressConditionWrite(Item item, float value)
        => value < item.Condition && frozenBottles.Contains(item);

    /// <summary>本回合开始或回合结束时重置结算锚点。</summary>
    internal static void ResetRoundState()
    {
        ClearFreeze();
        cacheTimer = 0f;
        WorkShiftTicker.Reset();
    }

    private static bool IsEnabled => Plugin.Config?.FuelBillingEnabled == true;

    /// <summary>
    /// 结算一次：按「每个反应堆每步 1/5 根」扣减 DLC 的 reactorfuel 资源。
    /// 走资源层而非直接改物品条件，是为了让扣减随 ResourceManager 一起存档并同步给客户端。
    /// </summary>
    private static void ChargeOnce(int steps, float multiplier)
    {
        int reactors = cachedReactorItems.Count;
        float fuelUnits = ReactorFractionPerStep * reactors * steps * multiplier;

        if (!TryDeductReactorFuel(fuelUnits, out float before, out float after))
        {
            ReportSkip("reactorfuel resource unavailable", steps);
            return;
        }

        Plugin.DebugConsole.NewMessage(
            $"[WorkShift] charge: steps={steps} reactors={reactors} multiplier={multiplier:0.00} " +
            $"fuel={fuelUnits:0.00} reactorfuel={before:0.00}->{after:0.00}",
            Color.White);
    }

    /// <summary>从当前己方哨站的资源里扣减燃料，并同步给客户端。</summary>
    private static bool TryDeductReactorFuel(float fuelUnits, out float before, out float after)
    {
        before = 0f;
        after = 0f;

        ResolveReflection();
        if (resourceManagerProperty is null || tryGetResourceMethod is null || amountProperty is null
            || !TryGetOwnOutpostData(out object? data))
        {
            return false;
        }

        try
        {
            if (resourceManagerProperty.GetValue(data) is not { } manager)
            {
                return false;
            }

            object?[] args = { ReactorFuelId, null };
            if (tryGetResourceMethod.Invoke(manager, args) is not true || args[1] is not { } resource)
            {
                return false;
            }

            before = amountProperty.GetValue(resource) is float amount ? amount : 0f;
            after = Math.Max(0f, before - fuelUnits);
            amountProperty.SetValue(resource, after);

            // 单机没有网络服务，同步失败不影响结算本身
            try
            {
                serverWriteResourcesMethod?.Invoke(data, new object[] { false });
            }
            catch
            {
                // 忽略：资源已落盘，界面会在下次刷新时取到新值
            }

            return true;
        }
        catch (Exception e)
        {
            WarnOnce("Failed to deduct outpost fuel: " + e.Message, Color.Red);
            return false;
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
        cachedOutpostSubs.Clear();

        if (Level.Loaded?.StartOutpost is not { } outpost)
        {
            return;
        }

        cachedIsOwnOutpost = ResolveOwnOutpost();
        if (!cachedIsOwnOutpost || !IsEnabled)
        {
            cachedOutpostSubs.Clear();
            return;
        }

        // 哨站的扩展模块也是独立 Submarine，只比对 outpost 会漏掉模块里的反应堆。
        // 但 GetConnectedSubs() 会把对接上来的玩家潜艇也算进来，必须按类型过滤掉，
        // 否则玩家自己的燃料棒也会被当成哨站消耗每班次扣 20%。
        HashSet<Submarine> outpostSubs = new() { outpost };
        foreach (Submarine connected in outpost.GetConnectedSubs())
        {
            SubmarineType type = connected.Info.Type;
            if (type is SubmarineType.Outpost or SubmarineType.OutpostModule)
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

    /// <summary>DLC 中 GetPersistentOutpostData 与 IsPlayerOwned 的反射句柄。</summary>
    private readonly record struct OwnOutpostProbe(MethodInfo Get, PropertyInfo Owned);

    /// <summary>所有同名 PersistentOutpostData 类型的探测句柄（客户端 / 服务端 DLC 各有一份）。</summary>
    private static readonly List<OwnOutpostProbe> ownOutpostProbes = new();

    /// <summary>哨站资源结算用的反射句柄：ResourceManager、TryGetResource、Resource.Amount。</summary>
    private static PropertyInfo? resourceManagerProperty;

    private static MethodInfo? tryGetResourceMethod;

    private static PropertyInfo? amountProperty;

    private static MethodInfo? serverWriteResourcesMethod;

    /// <summary>只有收集到可用句柄才置位，DLC 晚于插件加载时会重试。</summary>
    private static bool reflectionResolved;

    /// <summary>反射解析失败的原因只打印一次。</summary>
    private static bool warnedResolution;

    /// <summary>收集 DLC 哨站数据的反射句柄。</summary>
    private static void ResolveReflection()
    {
        if (reflectionResolved)
        {
            return;
        }

        ownOutpostProbes.Clear();

        foreach (Type type in AppDomain.CurrentDomain.GetAssemblies().SelectMany(SafeGetTypes))
        {
            if (type.FullName != "HomeAndHarbor.PersistentOutpostData")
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

        ResolveResourceReflection();

        reflectionResolved = ownOutpostProbes.Count > 0;
    }

    /// <summary>从哨站数据类型继续解析资源管理器与资源读写成员。</summary>
    private static void ResolveResourceReflection()
    {
        if (ownOutpostProbes.Count == 0)
        {
            return;
        }

        Type outpostType = ownOutpostProbes[0].Get.ReturnType;

        resourceManagerProperty = outpostType.GetProperty(
            "ResourceManager", BindingFlags.Public | BindingFlags.Instance);
        serverWriteResourcesMethod = outpostType.GetMethod(
            "ServerWriteResources", BindingFlags.Public | BindingFlags.Instance,
            null, new[] { typeof(bool) }, null);

        if (resourceManagerProperty is null)
        {
            return;
        }

        Type managerType = resourceManagerProperty.PropertyType;

        // TryGetResource 可能有多重载，按参数形态挑「(标识符, out 资源)」那一个
        tryGetResourceMethod = managerType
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

        if (tryGetResourceMethod?.GetParameters() is { Length: 2 } parameters)
        {
            Type? resourceType = parameters[1].ParameterType.GetElementType();
            amountProperty = resourceType?.GetProperty("Amount", BindingFlags.Public | BindingFlags.Instance);
        }
    }

    /// <summary>取当前己方哨站的数据对象；客户端 / 服务端两份 DLC 类型都试一遍。</summary>
    private static bool TryGetOwnOutpostData(out object? data)
    {
        data = null;

        Location? location = Level.Loaded?.StartLocation ?? GameMain.GameSession?.Campaign?.CurrentLocation;
        if (location is null)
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
                WarnOnce("Outpost data lookup failed: " + e.Message, Color.Red);
            }
        }

        return false;
    }

    /// <summary>当前哨站是否归玩家所有：优先关卡起始地点，其次战役当前地点。</summary>
    private static bool ResolveOwnOutpost()
    {
        ResolveReflection();

        if (ownOutpostProbes.Count == 0)
        {
            WarnOnce("[WorkShift] Home & Harbor DLC unresolved; outpost fuel billing stays inactive.", Color.Yellow);
            return false;
        }

        Location? location = Level.Loaded?.StartLocation ?? GameMain.GameSession?.Campaign?.CurrentLocation;
        if (location is null)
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
                WarnOnce("Own outpost check failed: " + e.Message, Color.Red);
            }
        }

        return false;
    }

    /// <summary>只打印一次诊断信息。</summary>
    private static void WarnOnce(string message, Color color)
    {
        if (warnedResolution)
        {
            return;
        }

        warnedResolution = true;
        Plugin.DebugConsole.NewMessage(message, color);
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
