using System.Diagnostics;
using Server.Qcat.LocalAdmin;

namespace Server.Qcat.Web;

// 独立版本目录只提供程序与 Web 静态资源，工作目录、配置和 data 始终使用原位置。
internal static class PanelUpgrade
{
    internal static string ErrorPath => Path.Combine(ReleasePackages.Root, "panel-error.txt");
    private const string Ready = "QCHA_PANEL_READY";
    private const string Switch = "--qcha-switch-panel";
    private static string Executable(string folder) => Path.Combine(folder, ReleasePackages.Exe("Bot"));
    public static string Folder => Path.GetDirectoryName(Environment.ProcessPath!)!;
    public static string? WebRoot => File.Exists(Path.Combine(Folder, "wwwroot", "index.html"))
        ? Path.Combine(Folder, "wwwroot") : null;

    private static Process Start(string folder, string[] args, string? ready = null)
    {
        var info = new ProcessStartInfo(Executable(folder)) { UseShellExecute = false };
        foreach (string arg in args) info.ArgumentList.Add(arg);
        if (ready != null) info.Environment[Ready] = ready;
        else info.Environment.Remove(Ready);
        return Process.Start(info)!;
    }

    public static void Schedule(string folder, string version, IHostApplicationLifetime lifetime)
    {
        if (!File.Exists(Executable(Folder)) || !File.Exists(Executable(folder)) ||
            !File.Exists(Path.Combine(folder, "wwwroot", "index.html")) ||
            !File.Exists(Path.Combine(folder, "runtime", "Server_Qcha.Bot.dll")))
            throw new IOException("请使用完整的自包含发布包");
        Start(Folder, [Switch, Environment.ProcessId.ToString(), folder, version, .. Environment.GetCommandLineArgs().Skip(1)]).Dispose();
        lifetime.StopApplication();
    }

    public static void NotifyReady(WebApplication app)
    {
        if (Environment.GetEnvironmentVariable(Ready) is not { } path) return;
        Environment.SetEnvironmentVariable(Ready, null);
        app.Lifetime.ApplicationStarted.Register(() => File.WriteAllText(path, ReleasePackages.Version));
    }

    public static async Task<bool> BootstrapAsync(string[] args)
    {
        if (args.FirstOrDefault() != Switch)
        {
            if (Environment.GetEnvironmentVariable(Ready) == null &&
                ReleasePackages.Active("Bot") is { } active && active != Folder &&
                ReleasePackages.IsNewerFolder(active))
            {
                Start(active, args).Dispose();
                return true;
            }
            return false;
        }
        try
        {
            using var previous = Process.GetProcessById(int.Parse(args[1]));
            if (!previous.WaitForExit(60000)) return true;
        }
        catch (ArgumentException) { }
        var ready = Path.Combine(ReleasePackages.Root, Guid.NewGuid() + ".ready");
        Process? candidate = null;
        try
        {
            candidate = Start(args[2], args[4..], ready);
            for (int i = 0; i < 300 && !candidate.HasExited; i++)
            {
                await Task.Delay(200);
                if (File.Exists(ready) && File.ReadAllText(ready) == args[3])
                {
                    await Task.Delay(1500);
                    if (candidate.HasExited) break;
                    File.Delete(ErrorPath);
                    ReleasePackages.Activate("Bot", args[2]);
                    return true;
                }
            }
            throw new IOException("新版面板未就绪");
        }
        catch (Exception ex)
        {
            if (candidate is { HasExited: false }) { candidate.Kill(); candidate.WaitForExit(); }
            File.WriteAllText(ErrorPath, "上次面板更新已回退：" + ex.Message);
            Start(Folder, args[4..]).Dispose();
            return true;
        }
        finally
        {
            candidate?.Dispose();
            File.Delete(ready);
        }
    }
}
