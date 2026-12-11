using Barotrauma;
using Barotrauma.Networking;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>哨站管理界面：在“完成模块建造”左侧插入“下一工作班次”按钮。</summary>
internal static class OutpostShiftButton
{
    private const string ButtonStyle = "OutpostManagementBlankButton";

    /// <summary>两个按钮各占父容器宽度的比例（原按钮原本为 0.2；合计 0.28 可避开居中的班次计数器）。</summary>
    private const float ButtonWidth = 0.14f;

    private static Type? uiType;
    private static FieldInfo? instanceField;
    private static FieldInfo? saveButtonField;

    private static GUIButton? injected;

    /// <summary>当前悬停描述是否为“无权限”，用于避免每帧重复赋值。</summary>
    private static bool tooltipShowsNoPermission;

    internal static void Install(ISimpleHookService hooks)
    {
        hooks.RegisterHook<PluginOnPreUpdateDelegate>(OnPreUpdate);
    }

    /// <summary>卸载时注销回调。</summary>
    internal static void Uninstall(ISimpleHookService hooks)
    {
        hooks.DeregisterHook<PluginOnPreUpdateDelegate>(OnPreUpdate);
    }

    /// <summary>卸载时移除注入按钮并断开回调。</summary>
    internal static void RemoveInjected()
    {
        if (injected is not { } button)
        {
            return;
        }

        button.OnClicked = null;

        if (button.Parent is { } parent)
        {
            parent.RemoveChild(button);
        }

        injected = null;
        tooltipShowsNoPermission = false;
    }

    /// <summary>每帧同步按钮的宿主与可见性；界面重建后重新插入。</summary>
    private static void OnPreUpdate(float deltaTime)
    {
        try
        {
            if (!TryResolveType())
            {
                injected = null;
                return;
            }

            GUIButton? saveButton = GetSaveButton();
            if (saveButton?.RectTransform.Parent is null)
            {
                injected = null;
                return;
            }

            if (injected?.RectTransform.Parent is null
                || injected.RectTransform.Parent != saveButton.RectTransform.Parent)
            {
                Inject(saveButton);
            }

            if (injected is null)
            {
                return;
            }

            bool allowed = IsAllowedToManageOutpost();

            injected.Visible = saveButton.Visible;
            injected.Enabled = saveButton.Visible && allowed;

            bool showsNoPermission = !allowed;
            if (tooltipShowsNoPermission != showsNoPermission)
            {
                tooltipShowsNoPermission = showsNoPermission;
                injected.ToolTip = TextManager.Get(
                    allowed ? "workshift.outpost.nextshift.tooltip" : "outpostbuilderui.nopermissions");
            }
        }
        catch (Exception e)
        {
            PluginCore.LogError("Outpost shift button update failed: " + e.Message);
        }
    }

    /// <summary>与原版“完成模块建造”使用同一套权限判定。</summary>
    private static bool IsAllowedToManageOutpost()
        => CampaignMode.AllowedToManageCampaign(ClientPermissions.ManageCampaign);

    /// <summary>
    /// 插入“下一工作班次”按钮并收窄原按钮。
    /// 容器是 childAnchor 为 CenterRight 的横向布局组，子项按顺序自右向左排列，故追加在末尾即位于原按钮左侧。
    /// </summary>
    private static void Inject(GUIButton saveButton)
    {
        if (saveButton.RectTransform.Parent is not { } parent)
        {
            injected = null;
            return;
        }

        saveButton.RectTransform.RelativeSize = new Vector2(ButtonWidth, saveButton.RectTransform.RelativeSize.Y);

        GUIButton button = new(
            new RectTransform(new Vector2(ButtonWidth, 1f), parent),
            TextManager.Get("workshift.outpost.nextshift"),
            style: ButtonStyle)
        {
            ToolTip = TextManager.Get("workshift.outpost.nextshift.tooltip"),
            OnClicked = OnClicked,
        };

        button.TextBlock.AutoScaleHorizontal = true;
        button.Visible = saveButton.Visible;
        button.Enabled = saveButton.Visible && IsAllowedToManageOutpost();
        tooltipShowsNoPermission = false;

        injected = button;
    }

    private static bool OnClicked(GUIButton button, object userData)
    {
        GUI.CreateVerificationPrompt("workshift.outpost.nextshift.confirm", Advance);
        return true;
    }

    /// <summary>推进一个工作班次并重新加载关卡：联机交给服务端执行。</summary>
    private static void Advance()
    {
        if (GameMain.Client != null)
        {
            PluginCore.RequestAdvanceShift();
        }
        else
        {
            PluginCore.AdvanceOneWorkShift();
        }
    }

    /// <summary>解析 DLC 的哨站管理界面类型（该类型不可在编译期引用）。</summary>
    private static bool TryResolveType()
    {
        if (instanceField is not null && saveButtonField is not null)
        {
            return true;
        }

        uiType ??= PluginCore.FindTypeInAssemblies(PluginCore.TypeNames.OutpostManagementUI);
        if (uiType is null)
        {
            return false;
        }

        instanceField ??= uiType.GetField("Instance", BindingFlags.Public | BindingFlags.Static);
        saveButtonField ??= uiType.GetField(
            "saveAndReloadLevelButton", BindingFlags.Instance | BindingFlags.NonPublic);

        return instanceField is not null && saveButtonField is not null;
    }

    private static GUIButton? GetSaveButton()
    {
        object? ui = instanceField?.GetValue(null);
        return ui is null ? null : saveButtonField?.GetValue(ui) as GUIButton;
    }
}
