using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using System.Collections.Generic;
using System.Linq;

namespace EditWorkShiftsTime;

/// <summary>按 ID 指定两个路径点：重判各自所处位置（门/梯子/通道/楼梯），并按需连接或断开。</summary>
internal static class OutpostWaypointLink
{
    /// <summary>结果代码：0 成功、1 找不到点、2 不在哨站、3 同一点、4 被结构阻挡、5 已连接、6 未连接、7 已断开、8 已重判。</summary>
    internal const int Ok = 0;
    internal const int NotFound = 1;
    internal const int NotInOutpost = 2;
    internal const int SamePoint = 3;
    internal const int Blocked = 4;
    internal const int AlreadyLinked = 5;
    internal const int NotLinked = 6;
    internal const int Disconnected = 7;
    internal const int Retyped = 8;

    /// <summary>连接两个点，并重判两个点的上下文。</summary>
    internal static int TryLink(int idA, int idB, IDebugConsole console)
    {
        try
        {
            int resolved = Resolve(idA, idB, console, out WayPoint pointA, out WayPoint pointB, out Submarine outpost);
            if (resolved != Ok)
            {
                return resolved;
            }

            bool alreadyLinked = pointA.linkedTo.Contains(pointB);

            if (!alreadyLinked && !HasLineOfSight(pointA, pointB))
            {
                console.NewMessage(
                    WorkShiftText.Format(
                        "workshift.cmd.waypoint.blocked",
                        ("[a]", idA.ToString()),
                        ("[b]", idB.ToString()),
                        ("[posa]", Position(pointA)),
                        ("[posb]", Position(pointB))),
                    Color.Red);
                return Blocked;
            }

            // 连接关系是否已存在与上下文是否正确无关，两者都要重判
            ReportContext(pointA, outpost, console, "A");
            ReportContext(pointB, outpost, console, "B");

            if (alreadyLinked)
            {
                console.NewMessage(
                    WorkShiftText.Format(
                        "workshift.cmd.waypoint.alreadylinked",
                        ("[a]", idA.ToString()),
                        ("[b]", idB.ToString()),
                        ("[posa]", Position(pointA)),
                        ("[posb]", Position(pointB))),
                    Color.Orange);
                return AlreadyLinked;
            }

            pointA.ConnectTo(pointB);
            console.NewMessage(
                WorkShiftText.Format(
                    "workshift.cmd.waypoint.linked",
                    ("[a]", idA.ToString()),
                    ("[b]", idB.ToString()),
                    ("[posa]", Position(pointA)),
                    ("[posb]", Position(pointB))),
                Color.Lime);
            return Ok;
        }
        catch (Exception e)
        {
            PluginCore.LogError("Waypoint link failed: " + e.Message);
            return Blocked;
        }
    }

    /// <summary>断开两个点之间的连接；retype 为真时同时重判两点上下文。</summary>
    internal static int TryDisconnect(int idA, int idB, bool retype, IDebugConsole console)
    {
        try
        {
            int resolved = Resolve(idA, idB, console, out WayPoint pointA, out WayPoint pointB, out Submarine outpost);
            if (resolved != Ok)
            {
                return resolved;
            }

            if (retype)
            {
                ReportContext(pointA, outpost, console, "A");
                ReportContext(pointB, outpost, console, "B");
            }

            if (!pointA.linkedTo.Contains(pointB))
            {
                console.NewMessage(
                    WorkShiftText.Format(
                        "workshift.cmd.waypoint.notlinked",
                        ("[a]", idA.ToString()),
                        ("[b]", idB.ToString()),
                        ("[posa]", Position(pointA)),
                        ("[posb]", Position(pointB))),
                    Color.Orange);
                return retype ? Retyped : NotLinked;
            }

            pointA.RemoveConnectionTo(pointB);
            console.NewMessage(
                WorkShiftText.Format(
                    "workshift.cmd.waypoint.disconnected",
                    ("[a]", idA.ToString()),
                    ("[b]", idB.ToString()),
                    ("[posa]", Position(pointA)),
                    ("[posb]", Position(pointB))),
                Color.Lime);
            return Disconnected;
        }
        catch (Exception e)
        {
            PluginCore.LogError("Waypoint disconnect failed: " + e.Message);
            return Blocked;
        }
    }

    /// <summary>只重判一个或多个点的上下文，不改变连接关系。</summary>
    internal static int TryRetype(IReadOnlyList<int> ids, IDebugConsole console)
    {
        try
        {
            if (!Level.IsLoadedOutpost || Level.Loaded?.StartOutpost is not { } outpost)
            {
                console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.notoutpost"), Color.Yellow);
                return NotInOutpost;
            }

            List<WayPoint> points = new();
            foreach (int id in ids)
            {
                WayPoint? point = FindWaypoint(id);
                if (point is null)
                {
                    console.NewMessage(
                        WorkShiftText.Format("workshift.cmd.waypoint.notfound", ("[id]", id.ToString())), Color.Yellow);
                    return NotFound;
                }

                if (point.Submarine != outpost)
                {
                    console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.notinoutpost"), Color.Yellow);
                    return NotInOutpost;
                }

                if (!points.Contains(point))
                {
                    points.Add(point);
                }
            }

            for (int i = 0; i < points.Count; i++)
            {
                ReportContext(points[i], outpost, console, $"#{i + 1}");
            }

            console.NewMessage(
                WorkShiftText.Format("workshift.cmd.waypoint.retyped", ("[count]", points.Count.ToString())),
                Color.Lime);
            return Retyped;
        }
        catch (Exception e)
        {
            PluginCore.LogError("Waypoint retype failed: " + e.Message);
            return NotFound;
        }
    }

    /// <summary>解析两个点并做归属与去重校验。</summary>
    private static int Resolve(
        int idA, int idB, IDebugConsole console, out WayPoint pointA, out WayPoint pointB, out Submarine outpost)
    {
        pointA = null!;
        pointB = null!;
        outpost = null!;

        if (!Level.IsLoadedOutpost || Level.Loaded?.StartOutpost is not { } currentOutpost)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.notoutpost"), Color.Yellow);
            return NotInOutpost;
        }

        outpost = currentOutpost;

        WayPoint? foundA = FindWaypoint(idA);
        if (foundA is null)
        {
            console.NewMessage(WorkShiftText.Format("workshift.cmd.waypoint.notfound", ("[id]", idA.ToString())), Color.Yellow);
            return NotFound;
        }

        WayPoint? foundB = FindWaypoint(idB);
        if (foundB is null)
        {
            console.NewMessage(WorkShiftText.Format("workshift.cmd.waypoint.notfound", ("[id]", idB.ToString())), Color.Yellow);
            return NotFound;
        }

        if (foundA == foundB)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.samepoint"), Color.Yellow);
            return SamePoint;
        }

        if (foundA.Submarine != outpost || foundB.Submarine != outpost)
        {
            console.NewMessage(WorkShiftText.Get("workshift.cmd.waypoint.notinoutpost"), Color.Yellow);
            return NotInOutpost;
        }

        pointA = foundA;
        pointB = foundB;
        return Ok;
    }

    private static WayPoint? FindWaypoint(int id)
        => WayPoint.WayPointList.FirstOrDefault(w => w.ID == id);

    /// <summary>两点之间是否有结构阻挡；楼梯与平台视为可通行。</summary>
    private static bool HasLineOfSight(WayPoint pointA, WayPoint pointB)
    {
        try
        {
            var hit = Submarine.PickBody(
                pointA.SimPosition, pointB.SimPosition, null, null, true, f => f.Body.UserData is Structure);

            return hit?.UserData is not Structure structure
                || structure.StairDirection != Direction.None
                || structure.IsPlatform;
        }
        catch (Exception e)
        {
            PluginCore.LogError("Waypoint visibility check failed: " + e.Message);
            return true;
        }
    }

    /// <summary>按所在位置重判上下文：门 → 梯子 → 开放通道 → 楼梯 → 普通地面。</summary>
    private static void ReportContext(WayPoint point, Submarine outpost, IDebugConsole console, string label)
    {
        string id = point.ID.ToString();
        string pos = Position(point);

        foreach (Item item in Item.ItemList)
        {
            if (item.Submarine != outpost || !item.Rect.Contains(point.WorldPosition))
            {
                continue;
            }

            if (item.GetComponent<Door>() is { LinkedGap: { } doorGap } door)
            {
                point.ConnectedGap = doorGap;
                point.Ladders = null;
                point.Stairs = null;
                PrintContext(console, "workshift.cmd.waypoint.context.door", label, id, pos, doorGap.ID);

                if (doorGap.IsDisabled)
                {
                    console.NewMessage(
                        WorkShiftText.Format(
                            "workshift.cmd.waypoint.door.disabled", ("[label]", label), ("[id]", id), ("[pos]", pos)),
                        Color.Orange);
                }

                return;
            }

            if (item.GetComponent<Ladder>() is { } ladder)
            {
                point.Ladders = ladder;
                point.ConnectedGap = null;
                point.Stairs = null;
                PrintContext(console, "workshift.cmd.waypoint.context.ladder", label, id, pos, null);
                return;
            }
        }

        foreach (Gap gap in MapEntity.MapEntityList.OfType<Gap>())
        {
            if (gap.Submarine == outpost && gap.Rect.Contains(point.WorldPosition))
            {
                point.ConnectedGap = gap;
                point.Ladders = null;
                point.Stairs = null;
                PrintContext(console, "workshift.cmd.waypoint.context.gap", label, id, pos, gap.ID);
                return;
            }
        }

        foreach (Structure structure in MapEntity.MapEntityList.OfType<Structure>())
        {
            if (structure.Submarine != outpost || structure.StairDirection == Direction.None)
            {
                continue;
            }

            if (structure.Rect.Contains(point.WorldPosition))
            {
                point.Stairs = structure;
                point.ConnectedGap = null;
                point.Ladders = null;
                PrintContext(console, "workshift.cmd.waypoint.context.stairs", label, id, pos, null);
                return;
            }
        }

        point.ConnectedGap = null;
        point.Ladders = null;
        point.Stairs = null;
        PrintContext(console, "workshift.cmd.waypoint.context.ground", label, id, pos, null);
    }

    private static string Position(WayPoint point)
        => $"({(int)point.WorldPosition.X}, {(int)point.WorldPosition.Y})";

    private static void PrintContext(
        IDebugConsole console, string key, string label, string id, string pos, ushort? gapId)
    {
        console.NewMessage(
            gapId.HasValue
                ? WorkShiftText.Format(
                    key, ("[label]", label), ("[id]", id), ("[pos]", pos), ("[gap]", gapId.Value.ToString()))
                : WorkShiftText.Format(key, ("[label]", label), ("[id]", id), ("[pos]", pos)),
            Color.White);
    }
}
