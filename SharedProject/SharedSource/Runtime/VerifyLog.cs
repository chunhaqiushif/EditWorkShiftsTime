using Barotrauma;
using System.Text;

namespace EditWorkShiftsTime;

/// <summary>
/// 临时验证日志：写插件目录下的 <c>workshift-verify.txt</c>。
/// 本次功能验证完成后，删除本文件与各处 <c>VerifyLog</c> 调用即可。
/// </summary>
internal static class VerifyLog
{
    private static string? path;
    private static bool disabled;

    /// <summary>建文件并写头；失败时静默禁用，不影响模组功能。</summary>
    internal static void Init()
    {
        try
        {
            string dir = System.IO.Path.GetDirectoryName(typeof(VerifyLog).Assembly.Location) is { Length: > 0 } d
                ? d
                : AppContext.BaseDirectory;

            path = System.IO.Path.Combine(dir, "workshift-verify.txt");
            System.IO.File.WriteAllText(path, string.Empty, Encoding.UTF8);
            Write($"start, network={(GameMain.NetworkMember is { IsClient: true } ? "client" : "single/server")}");
        }
        catch (Exception e)
        {
            disabled = true;
            PluginCore.LogError("Verify log disabled: " + e.Message);
        }
    }

    /// <summary>追加一行；任何异常都直接禁用日志，不向上抛。</summary>
    internal static void Write(string message)
    {
        if (disabled || path is null)
        {
            return;
        }

        try
        {
            System.IO.File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}", Encoding.UTF8);
        }
        catch
        {
            disabled = true;
        }
    }
}
