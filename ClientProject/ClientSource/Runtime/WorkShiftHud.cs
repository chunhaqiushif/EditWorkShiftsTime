using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System.Reflection;

namespace EditWorkShiftsTime;

/// <summary>战役地图左上角的班次剩余时间，紧接在 LAT / LON 文本之后显示。</summary>
internal static class WorkShiftHud
{
    private static readonly FieldInfo? HudVisibilityField =
        typeof(Map).GetField("hudVisibility", BindingFlags.Instance | BindingFlags.NonPublic);

    internal static void Install(ISimpleHookService hooks)
    {
        hooks.RegisterHook<PluginCampaignMapAfterDrawDelegate>(OnMapDrawn);
    }

    /// <summary>卸载时注销回调。</summary>
    internal static void Uninstall(ISimpleHookService hooks)
    {
        hooks.DeregisterHook<PluginCampaignMapAfterDrawDelegate>(OnMapDrawn);
    }

    private static void OnMapDrawn(
        CampaignMode campaign, Map map, SpriteBatch spriteBatch,
        GUICustomComponent mapContainer, float zoom, MapGenerationParams generationParams)
    {
        try
        {
            if (Plugin.Config is null)
            {
                return;
            }

            Rectangle rect = mapContainer.Rect;
            float inset = GUI.IntScale(PluginCore.Tuning.MapHudLayout.AnchorInset);
            Vector2 anchor = new(rect.X + inset, rect.Y + inset);

            // 按原版同一表达式重建 LAT / LON 文本，量取宽度后接在它右侧
            string latLon = "LAT " + (0f - map.DrawOffset.Y) / 100f + "   LON " + (0f - map.DrawOffset.X) / 100f;
            float offsetX = GUIStyle.SmallFont.MeasureString(latLon).X
                            + GUI.IntScale(PluginCore.Tuning.MapHudLayout.Gap);

            int remaining = Plugin.Config.GetRemainingSecondsForDisplay();
            string text = WorkShiftText.Format(
                "workshift.hud.remaining", ("[remaining]", $"{remaining / 60}:{remaining % 60:00}"));

            GUI.DrawString(
                spriteBatch,
                anchor + Vector2.UnitX * offsetX,
                text,
                generationParams.IndicatorColor * GetHudVisibility(map),
                null,
                0,
                GUIStyle.SmallFont);
        }
        catch (Exception e)
        {
            PluginCore.LogError("Map HUD draw failed: " + e.Message);
        }
    }

    /// <summary>地图 HUD 的淡入淡出系数，与原版 LAT / LON 使用同一个值。</summary>
    private static float GetHudVisibility(Map map)
        => HudVisibilityField?.GetValue(map) is float visibility ? visibility : 1f;
}
