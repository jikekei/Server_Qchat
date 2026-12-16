using System.Reflection;
using YamlDotNet.RepresentationModel;

namespace Server.Qcat.LocalAdmin;

public sealed record PluginInfo(string Id, string Name, bool Beta, string? Current, string? Error,
    string? State, string? Detail, bool Global = false);
public sealed record ComponentInstall(string Tag, string Component, string[]? ServerIds = null, Guid? Transaction = null);
public sealed record SystemInventory(PluginInfo[] Plugins, string? Worker, string? Message, bool Busy, string? Host = null);

public sealed partial class ServerUpdateService
{
    private string LabRoot()
    {
        var root = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!OperatingSystem.IsWindows() && root.Length == 0)
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
        return string.IsNullOrWhiteSpace(_options.LabApiDirectory)
            ? Path.Combine(root, "SCP Secret Laboratory", "LabAPI") : Path.GetFullPath(_options.LabApiDirectory);
    }

    internal sealed record PluginLocation(string Root, string Plugin, bool Beta, string Scope, string Dependencies);
    private sealed record Installation(string Id, LocalServerInstance[] Members, PluginLocation Paths, bool Shared);
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static string[] Directories(YamlMappingNode config, string key, int port)
    {
        if (!config.Children.TryGetValue(new YamlScalarNode(key), out var node)) return ["global", port.ToString()];
        if (node is not YamlSequenceNode list) throw new IOException($"请检查 {key}，应为目录列表");
        return list.Children.Select(p =>
        {
            if (p is not YamlScalarNode { Value: { } text }) throw new IOException($"请检查 {key} 中的目录");
            var value = text.Replace("$port", port.ToString()).Replace((char)92, '/').TrimEnd('/');
            if (string.IsNullOrWhiteSpace(value) || Path.IsPathRooted(value) || value.Split('/').Contains(".."))
                throw new IOException($"{key} 需要相对目录");
            return Path.GetRelativePath(Path.GetFullPath("."), Path.GetFullPath(value));
        }).Distinct(PathComparer).ToArray();
    }

    private PluginLocation PluginPaths(LocalServerInstance instance, HashSet<string> blocked, string[]? dependencies = null)
    {
        var lab = LabRoot();
        var def = instance.Definition;
        int port = def.GamePort;
        var file = Path.Combine(lab, $"LabApi-{port}.yml");
        var config = new YamlMappingNode();
        if (File.Exists(file))
        {
            using var reader = File.OpenText(file);
            var yaml = new YamlStream();
            yaml.Load(reader);
            if (yaml.Documents.Count != 1 || yaml.Documents[0].RootNode is not YamlMappingNode settings)
                throw new IOException($"无法读取 LabApi-{port}.yml");
            config = settings;
        }
        var dirs = Directories(config, "plugin_paths", port);
        string Dll(string dir, string name) => Path.Combine(lab, "plugins", dir, name);
        var found = dirs.Where(d => File.Exists(Dll(d, "Server_Qcha.dll"))).ToArray();
        if (found.Length > 1)
        {
            foreach (var dir in found) blocked.Add(Dll(dir, "Server_Qcha.dll"));
            throw new IOException($"端口 {port} 重复安装 Server_Qcha.dll：{string.Join("、", found)}");
        }
        if (found.Length == 0)
        {
            if (dirs.Any(d => File.Exists(Dll(d, "Server_NapCha_API.dll"))))
                throw new IOException("仅检测到 Server_NapCha_API.dll，无法用 Server_Qcha.dll 更新包替换");
            throw new IOException($"未找到 Server_Qcha.dll，请检查 LabApi-{port}.yml 的 plugin_paths 和插件目录");
        }
        var scope = found[0];
        var dll = Dll(scope, "Server_Qcha.dll");
        bool existingBlock = !blocked.Add(dll);
        var game = Path.GetDirectoryName(Path.GetFullPath(def.ExecutablePath))!;
        var managed = Path.Combine(game, "SCPSL_Data", "Managed");
        if (!File.Exists(Path.Combine(managed, "LabApi.dll"))) throw new IOException("无法识别游戏的 LabAPI 版本");
        var beta = File.Exists(Path.Combine(managed, "Northwood.SCPSL.dll"));
        var deps = Path.Combine(Path.GetDirectoryName(dll)!, "dependencies");
        if (beta || config.Children.ContainsKey(new YamlScalarNode("dependency_paths")))
        {
            var paths = Directories(config, "dependency_paths", port);
            string Dep(string dir) => Path.Combine(lab, "dependencies", dir);
            var files = dependencies ?? ["0Harmony.dll", "MySqlConnector.dll"];
            var existing = paths.Where(d => files.Any(name => File.Exists(Path.Combine(Dep(d), name)))).ToArray();
            if (existing.Length > 1) throw new IOException($"端口 {port} 的插件依赖分布在多个目录，请检查 dependency_paths");
            var selected = existing.SingleOrDefault() ?? paths.FirstOrDefault(d => PathComparer.Equals(d, scope))
                ?? (paths.Length == 1 ? paths[0] : null);
            if (selected == null) throw new IOException($"端口 {port} 无法确定依赖目录，请检查 dependency_paths");
            deps = Dep(selected);
        }
        if (!existingBlock) blocked.Remove(dll);
        return new(lab, dll, beta, scope, deps);
    }

    private void ValidateDependencies(Installation item, string source)
    {
        var files = Directory.GetFiles(Path.Combine(source, "dependencies"), "*.dll")
            .Select(path => Path.GetFileName(path)).ToArray();
        foreach (var member in item.Members)
            if (PluginPaths(member, new(PathComparer), files) != item.Paths)
                throw new IOException($"{member.Name} 的依赖目录已变化，请检查 dependency_paths");
    }

    private static string PluginVersion(string file) => AssemblyName.GetAssemblyName(file).Version!.ToString(3);

    private List<Installation> Scan(List<PluginInfo> errors)
    {
        var blocked = new HashSet<string>(PathComparer);
        var found = new List<(LocalServerInstance Server, PluginLocation Paths)>();
        foreach (var server in _manager.Instances)
        {
            try { found.Add((server, PluginPaths(server, blocked))); }
            catch (Exception ex) { errors.Add(new(server.Id, server.Name, false, null, ex.Message, null, null)); }
        }
        var result = new List<Installation>();
        foreach (var group in found.GroupBy(i => i.Paths.Plugin, PathComparer))
        {
            var paths = group.First().Paths;
            var members = group.Select(i => i.Server).ToArray();
            bool shared = members.Length > 1 || PathComparer.Equals(paths.Scope, "global");
            var id = shared ? "labapi:" + paths.Scope : members[0].Id;
            if (blocked.Contains(paths.Plugin) || found.Any(i => !PathComparer.Equals(i.Paths.Plugin, paths.Plugin)
                && PathComparer.Equals(i.Paths.Dependencies, paths.Dependencies)))
            {
                errors.Add(new(id, string.Join("、", members.Select(i => i.Name)), false, null,
                    "其他服务器存在插件冲突或共用同一依赖目录，请先检查配置", null, null, shared));
                continue;
            }
            if (group.Any(i => i.Paths.Beta != paths.Beta || !PathComparer.Equals(i.Paths.Dependencies, paths.Dependencies)))
            {
                errors.Add(new(id, string.Join("、", members.Select(i => i.Name)), false, null,
                    "共享插件对应的游戏版本或依赖目录不一致，请检查 dependency_paths", null, null, true));
                continue;
            }
            result.Add(new(id, members, paths, shared));
        }
        return result;
    }

    public PluginInfo[] Plugins()
    {
        var rows = new List<PluginInfo>();
        foreach (var item in Scan(rows))
        {
            var p = item.Paths;
            string name = string.Join("、", item.Members.Select(i => i.Name));
            if (item.Shared) name = (p.Scope == "global" ? "全局共享" : "共享 " + p.Scope) + " · " + name;
            _jobs.TryGetValue(item.Id, out var job);
            if (job?.Mode != "plugin") job = null;
            try
            {
                var warning = item.Shared && item.Members.Any(i => i.Running) ? "更新共享插件前请停止所有共用服务器" : null;
                rows.Add(new(item.Id, name, p.Beta, PluginVersion(p.Plugin), warning, job?.State, job?.Error ?? job?.Message, item.Shared));
            }
            catch (Exception ex) { rows.Add(new(item.Id, name, p.Beta, null, ex.Message, null, null, item.Shared)); }
        }
        return rows.ToArray();
    }

    public async Task InstallPluginsAsync(ProductRelease release, string[] ids, CancellationToken ct)
    {
        var pending = new List<(LocalServerInstance Instance, string Source, PluginLocation Paths)>();
        var shared = new List<(Installation Item, string Source)>();
        var installations = Scan([]);
        if (ids.Length == 0) throw new InvalidOperationException("请选择服务器");
        foreach (var id in ids.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var item = installations.SingleOrDefault(i => i.Id == id) ?? throw new IOException("插件分组已变化，请重新检查");
            var paths = item.Paths;
            var (asset, version) = release.Plugin(paths.Beta);
            if (asset == null || version == null) throw new InvalidOperationException("此版本无匹配的插件包");
            if (Version.Parse(PluginVersion(paths.Plugin)) >= Version.Parse(version)) continue;
            string source = await ReleasePackages.ExtractAsync(asset, ct);
            var dll = Path.Combine(source, "Server_Qcha.dll");
            if (PluginVersion(dll) != version || !File.Exists(Path.Combine(source, "dependencies", "0Harmony.dll")))
                throw new InvalidDataException("插件版本或依赖与发布包不符");
            ValidateDependencies(item, source);
            if (item.Shared) shared.Add((item, source));
            else pending.Add((item.Members[0], source, paths));
        }

        var jobs = new List<(LocalServerInstance Instance, UpdateJob Job, string Source, PluginLocation Paths)>();
        try
        {
            foreach (var (instance, source, paths) in pending)
            {
                ct.ThrowIfCancellationRequested();
                if (!instance.TryBeginUpdate()) throw new InvalidOperationException(instance.Name + " 正在更新");
                jobs.Add((instance, new UpdateJob { ServerId = instance.Id, StartedAt = DateTime.Now, Mode = "plugin",
                    WasRunning = instance.Running, Cts = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token) }, source, paths));
            }
            if (shared.Count > 0) InstallShared(shared);
        }
        catch
        {
            foreach (var (instance, job, _, _) in jobs)
            {
                instance.EndUpdate();
                job.Cts.Dispose();
            }
            throw;
        }

        foreach (var (instance, job, _, _) in jobs)
            _jobs[instance.Id] = job;

        var completion = Task.Run(async () =>
        {
            bool blocked = false;
            foreach (var (instance, job, source, paths) in jobs)
            {
                if (blocked || job.Cts.IsCancellationRequested)
                {
                    Finish(instance, job, false, blocked ? "前一个端口未通过验证，未更新此端口" : "插件更新已取消",
                        null, state: blocked ? "skipped" : "canceled");
                    instance.EndUpdate();
                    job.Cts.Dispose();
                    continue;
                }
                await ApplyPluginAsync(instance, job, source, paths);
                blocked = job.State is "unverified" or "failed";
            }
        });
        foreach (var (_, job, _, _) in jobs)
            job.Completion = completion;
    }

    private void InstallShared(List<(Installation Item, string Source)> shared)
    {
        var locked = new List<LocalServerInstance>();
        var changed = new List<(string Target, string? Backup)>();
        try
        {
            var members = shared.SelectMany(i => i.Item.Members);
            foreach (var instance in members)
            {
                if (!instance.TryBeginUpdate()) throw new IOException(instance.Name + " 正在更新");
                locked.Add(instance);
                instance.SetStartBlocked(true);
                if (instance.Running) throw new IOException("请先停止所有共用服务器");
            }
            var current = Scan([]);
            foreach (var (item, source) in shared)
            {
                var match = current.SingleOrDefault(i => i.Id == item.Id);
                if (match?.Paths != item.Paths || !match.Members.SequenceEqual(item.Members))
                    throw new IOException("共享插件路径或游戏版本已变化");
                ValidateDependencies(item, source);
                CopyPlugin(source, item.Paths, ReleasePackages.Root, changed);
            }
        }
        catch
        {
            RestorePlugin(changed);
            throw;
        }
        finally
        {
            foreach (var instance in locked)
            {
                instance.SetStartBlocked(false);
                instance.EndUpdate();
            }
        }
    }

    private static void RestorePlugin(List<(string Target, string? Backup)> changed)
    {
        foreach (var (target, saved) in changed)
            if (saved == null) File.Delete(target); else File.Copy(saved, target, true);
    }

    internal static void CopyPlugin(string source, PluginLocation paths,
        string updateRoot, List<(string Target, string? Backup)> changed)
    {
        var deps = paths.Dependencies;
        Directory.CreateDirectory(deps);
        var backup = Path.Combine(updateRoot, "plugin-backup", paths.Scope);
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
    }

    private async Task ApplyPluginAsync(LocalServerInstance instance, UpdateJob job, string source,
        PluginLocation paths)
    {
        var ct = job.Cts.Token;
        var changed = new List<(string Target, string? Backup)>();
        // 进入本端口的处理阶段时再取状态，以用户在排队期间的启停为准。
        bool restart = instance.Running;
        bool stoppedForUpdate = false;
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
            if (instance.Running)
            {
                if (!await StopInstanceAsync(instance, job, ct))
                    throw new IOException("无法停止游戏进程");
                stoppedForUpdate = true;
            }
            var current = Scan([]).SingleOrDefault(i => !i.Shared && i.Members[0] == instance);
            if (current?.Paths != paths) throw new IOException("游戏版本或插件路径已变化，请重新检查");
            ValidateDependencies(current, source);
            CopyPlugin(source, paths, ReleasePackages.Root, changed);
            if (!restart)
            {
                Finish(instance, job, true, "插件文件已更新，待下次启动验证", null, state: "awaitingStartup");
                return;
            }

            long beforeStart = instance.LastSeq;
            job.LastExit = null;
            instance.ExitInterceptor = info => { job.LastExit = info; return true; };
            instance.SetStartBlocked(false);
            var start = instance.Start();
            if (!start.Success) throw new IOException(start.Error ?? start.Message);
            job.State = "verifying";
            if (await VerifyStartupAsync(instance, job, ct) is { } failure) throw new IOException(failure);
            var health = await VerifyPluginCommandAsync(instance, paths.Root, beforeStart, ct);
            if (!instance.Running || health == PluginCommandHealth.PluginFailed)
                throw new IOException(!instance.Running ? "游戏进程在插件验证期间退出" : "日志明确报告 Qcha 插件加载或启动失败");
            if (health != PluginCommandHealth.Healthy)
            {
                Finish(instance, job, true, "游戏服已启动，但未验证 Qcha 命令服务；保留更新，跳过本批其余端口",
                    null, state: "unverified");
                return;
            }
            Finish(instance, job, true, "LabAPI 插件已更新，Qcha 只读查询通过", null);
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
                    RestorePlugin(changed);
                }
                instance.SetStartBlocked(false);
                string recovery = changed.Count > 0 ? "，已恢复旧文件" : "";
                if (restart && (changed.Count > 0 || stoppedForUpdate || job.LastExit is not null) &&
                    !instance.Running && !_shutdown.IsCancellationRequested)
                {
                    long beforeRecovery = instance.LastSeq;
                    job.LastExit = null;
                    var resumed = instance.Start();
                    if (!resumed.Success)
                        recovery += "，旧版游戏服启动失败";
                    else if (await VerifyStartupAsync(instance, job, _shutdown.Token) is not null)
                        recovery += "，旧版游戏服未通过启动检查";
                    else if (await VerifyPluginCommandAsync(instance, paths.Root, beforeRecovery, _shutdown.Token)
                        == PluginCommandHealth.Healthy && instance.Running)
                        recovery += "，旧版 Qcha 只读查询通过";
                    else
                        recovery += "，旧版 Qcha 命令服务尚未验证";
                }
                Finish(instance, job, false, null, ex.Message + recovery);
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
