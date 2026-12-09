using Barotrauma;

namespace EditWorkShiftsTime;

/// <summary>控制台文本：按当前语言取本地化文本，缺失时退回文本键本身。</summary>
internal static class WorkShiftText
{
    internal static string Get(string key) => TextManager.Get(key).Value;

    /// <summary>取本地化文本并替换 [占位符]。</summary>
    internal static string Format(string key, params (string Token, string Value)[] variables)
    {
        string text = Get(key);

        foreach ((string token, string value) in variables)
        {
            text = text.Replace(token, value);
        }

        return text;
    }
}
