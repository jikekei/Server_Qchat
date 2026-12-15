using System.Reflection;

namespace Server.Qcat.LocalAdmin;

public sealed record PluginInfo(string Id, string Name, bool Beta, string? Current, string? Error,
    string? State, string? Detail);
public sealed record ComponentInstall(string Tag, string Component, string[]? ServerIds = null);
public sealed record SystemInventory(PluginInfo[] Plugins, string? Worker, string? Message, bool Busy);

public sealed partial class ServerUpdateService
{
    private (string Root, string Plugin, bool Beta) PluginPaths(LocalServerInstance instance)
    {
        var def = instance.Definition;
        var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!OperatingSystem.IsWindows() && root.Length == 0)
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        var lab = string.IsNullOrWhiteSpace(_options.LabApiDirectory)
            ? Path.Combine(root, "SCP Secret Laboratory", "LabAPI") : Path.GetFullPath(_options.LabApiDirectory);
        var game = Path.GetDirectoryName(Path.GetFullPath(def.ExecutablePath))!;
        var managed = Path.Combine(game, "SCPSL_Data", "Managed");
        var beta = File.Exists(Path.Combine(managed, "Northwood.SCPSL.dll"));
        string dll = Path.Combine(lab, "plugins", def.GamePort.ToString(), "Server_Qcha.dll");
        if (!File.Exists(dll)) throw new IOException("未找到按端口安装的插件：" + dll);
        if (!File.Exists(Path.Combine(managed, "LabApi.dll"))) throw new IOException("无法识别游戏的 LabAPI 版本");
        return (lab, dll, beta);
    }

    private static string PluginVersion(string file) => AssemblyName.GetAssemblyName(file).Version!.ToString(3);

    public PluginInfo[] Plugins() => _manager.Instances.Select(instance =>
    {
        _jobs.TryGetValue(instance.Id, out var job);
        if (job?.Mode != "plugin") job = null;
        try
        {
            var paths = PluginPaths(instance);
            return new PluginInfo(instance.Id, instance.Name, paths.Beta, PluginVersion(paths.Plugin), null,
                job?.State, job?.Error ?? job?.Message);
        }
        catch (Exception ex) { return new PluginInfo(instance.Id, instance.Name, false, null, ex.Message, job?.State, job?.Error); }
    }).ToArray();

    public async Task InstallPluginsAsync(ProductRelease release, string[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) throw new InvalidOperationException("请选择服务器");
        foreach (var id in ids.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var instance = _manager.Find(id) ?? throw new InvalidOperationException("服务器不存在");
            var paths = PluginPaths(instance);
            var (asset, version) = release.Plugin(paths.Beta);
            if (asset == null || version == null) throw new InvalidOperationException("此版本无匹配的插件包");
            if (Version.Parse(PluginVersion(paths.Plugin)) >= Version.Parse(version)) continue;
            string source = await ReleasePackages.ExtractAsync(asset, ct);
            var dll = Path.Combine(source, "Server_Qcha.dll");
            if (PluginVersion(dll) != version || !File.Exists(Path.Combine(source, "dependencies", "0Harmony.dll")))
                throw new InvalidDataException("插件版本或依赖与发布包不符");
            if (!instance.TryBeginUpdate()) throw new InvalidOperationException(instance.Name + " 正在更新");
            var job = new UpdateJob { ServerId = id, StartedAt = DateTime.Now, Mode = "plugin",
                WasRunning = instance.Running, Cts = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token) };
            _jobs[id] = job;
            job.Completion = Task.Run(() => ApplyPluginAsync(instance, job, source, paths));
        }
    }

    private async Task ApplyPluginAsync(LocalServerInstance instance, UpdateJob job, string source,
        (string Root, string Plugin, bool Beta) paths)
    {
        var ct = job.Cts.Token;
        var changed = new List<(string Target, string? Backup)>();
        bool restart = job.WasRunning;
        try
        {
            if (restart)
            {
                var reason = await WaitForApplyMomentAsync(instance, job, ct);
                restart = reason != "userStopped";
                if (reason == "cancel" || job.CancelRequested)
                {
                    if (job.RestartScheduled && instance.Running)
                        await SetRestartNextRoundAsync(instance, job, false, ct);
                    Finish(instance, job, false, null, "插件更新已取消", state: "canceled");
                    return;
                }
            }
            ct.ThrowIfCancellationRequested();
            job.State = "applying";
            instance.SetStartBlocked(true);
            if (instance.Running && !await StopInstanceAsync(instance, job, ct))
                throw new IOException("无法停止游戏进程");
            var current = PluginPaths(instance);
            if (current != paths) throw new IOException("游戏版本或插件路径已变化，请重新检查");
            string deps = paths.Beta ? Path.Combine(paths.Root, "dependencies", instance.Definition.GamePort.ToString())
                : Path.Combine(Path.GetDirectoryName(paths.Plugin)!, "dependencies");
            Directory.CreateDirectory(deps);
            var backup = Path.Combine(ReleasePackages.Root, "plugin-backup", instance.Definition.GamePort.ToString());
            Directory.CreateDirectory(backup);
            foreach (string file in Directory.GetFiles(Path.Combine(source, "dependencies"), "*.dll")
                .Append(Path.Combine(source, "Server_Qcha.dll")))
            {
                string name = Path.GetFileName(file);
                string target = name == "Server_Qcha.dll" ? paths.Plugin : Path.Combine(deps, name);
                string? saved = File.Exists(target) ? Path.Combine(backup, name) : null;
                if (saved != null) File.Copy(target, saved, true);
                changed.Add((target, saved));
                File.Copy(file, target, true);
            }
            string message = "插件文件已更新，下次启动生效";
            if (restart)
            {
                long beforeStart = instance.LastSeq;
                instance.ExitInterceptor = info => { job.LastExit = info; return true; };
                instance.SetStartBlocked(false);
                var start = instance.Start();
                if (!start.Success) throw new IOException(start.Error ?? start.Message);
                job.State = "verifying";
                if (await VerifyStartupAsync(instance, job, ct) is { } failure) throw new IOException(failure);
                bool loaded = instance.ReadLines(beforeStart, int.MaxValue, out _, out _, out _)
                    .Any(line => line.Text.Contains("[Server_Qcha] TCP 命令服务已启动", StringComparison.Ordinal));
                message = loaded ? "LabAPI 插件已更新，命令服务已启动" : "游戏服已启动，尚未从日志确认插件命令服务";
            }
            Finish(instance, job, true, message, null);
        }
        catch (Exception ex)
        {
            try
            {
                if (changed.Count > 0)
                {
                    instance.SetStartBlocked(true);
                    if (instance.Running && !await StopInstanceAsync(instance, job, CancellationToken.None))
                        throw new IOException("回滚前无法停止游戏进程");
                    foreach (var (target, saved) in changed)
                        if (saved == null) File.Delete(target); else File.Copy(saved, target, true);
                }
                instance.ExitInterceptor = null;
                instance.SetStartBlocked(false);
                if (restart && !instance.Running && !_shutdown.IsCancellationRequested)
                {
                    var resumed = instance.Start();
                    if (!resumed.Success) throw new IOException(resumed.Error ?? resumed.Message);
                }
                Finish(instance, job, false, null, ex.Message + (changed.Count > 0 ? "，已恢复旧文件" : ""));
            }
            catch (Exception rollback) { Finish(instance, job, false, null, ex.Message + "，回滚失败：" + rollback.Message); }
        }
        finally
        {
            job.Unsubscribe?.Invoke();
            instance.ExitInterceptor = null;
            instance.SetStartBlocked(false);
            instance.EndUpdate();
            job.Cts.Dispose();
        }
    }
}
