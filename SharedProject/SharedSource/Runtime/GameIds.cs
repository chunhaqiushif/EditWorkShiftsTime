using Barotrauma;

namespace EditWorkShiftsTime;

/// <summary>本模组使用的内容标识与文本键，集中在此以免字面量散落。</summary>
internal static partial class PluginCore
{
    /// <summary>设置项标识。</summary>
    internal static class SettingIds
    {
        internal static readonly Identifier Length = "workshift.lengthminutes".ToIdentifier();
        internal static readonly Identifier FuelBilling = "workshift.fuelbilling".ToIdentifier();
        internal static readonly Identifier CrewInSub = "workshift.crewinsub".ToIdentifier();
        internal static readonly Identifier ResearchPerShift = "workshift.researchpershift".ToIdentifier();
        internal static readonly Identifier StrictOutpostCrew = "workshift.strictoutpostcrew".ToIdentifier();
    }

    /// <summary>游戏与 DLC 的内容标识。</summary>
    internal static class Ids
    {
        /// <summary>DLC 中代表哨站燃料的合并资源。</summary>
        internal static readonly Identifier ReactorFuel = "reactorfuel".ToIdentifier();

        internal static readonly Identifier ResearchPoints = "researchpoints".ToIdentifier();

        internal static readonly Identifier EthanolGenerator = "ethanolpowergenerator".ToIdentifier();

        internal static readonly Identifier Ethanol = "ethanol".ToIdentifier();
    }

    /// <summary>需要反射访问的 DLC 类型全名。</summary>
    internal static class TypeNames
    {
        internal const string PersistentOutpostData = "HomeAndHarbor.PersistentOutpostData";
        internal const string OutpostDwellerManager = "HomeAndHarbor.OutpostDwellerManager";
        internal const string WorkstationComponent = "HomeAndHarbor.WorkstationComponent";
        internal const string ResourceGenerator = "HomeAndHarbor.ResourceGenerator";
        internal const string OutpostManagementUI = "HomeAndHarbor.OutpostManagementUI";
        internal const string OutpostResourcesUI = "HomeAndHarbor.OutpostResourcesUI";
        internal const string ResearchManager = "HomeAndHarbor.ResearchManager";
    }

    /// <summary>控制台指令名。</summary>
    internal static class Commands
    {
        internal const string Sync = "syncworkshifts";
        internal const string OwnOutpost = "ownthisoutpost";
        internal const string UnlockResearch = "finishoutpostresearchnow";
    }

    /// <summary>网络与 Harmony 实例名。</summary>
    internal static class InstanceNames
    {
        internal const string ResearchPatch = "EditWorkShiftsTime.research";
        internal const string ResourceLabelPatch = "EditWorkShiftsTime.resourcelabel";
        internal const string RoundRestartCoroutine = "WorkShift.RestartRound";
        internal const string LevelTransitionCoroutine = "LevelTransition";
    }
}
