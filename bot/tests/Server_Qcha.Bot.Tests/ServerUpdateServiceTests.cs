using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Server.Qcat.Configuration;
using Server.Qcat.LocalAdmin;
using Server.Qcat.LocalAdmin.Models;
using System.Text.Json;
using Xunit;

namespace Server_Qcha.Bot.Tests;

/// <summary>
/// SteamCMD 更新测试。类 Unix 上用 bash 脚本模拟 steamcmd.sh，并用 FakeGame（tests/LocalAdmin.SmokeTest）
/// 模拟 SCPSL：restartnextround 开关、回合重启、空闲态与「坏掉的新版本」。
/// </summary>
public class ServerUpdateServiceTests
{
    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public TestHostEnvironment(string root) => ContentRootPath = root;
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Test";
        public string ContentRootPath { get; set; }
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class Env : IAsyncDisposable
    {
        public required LocalAdminManager Manager { get; init; }
        public required ServerUpdateService Updater { get; init; }
        public required string Root { get; init; }
        public required string Live { get; init; }
        public LocalServerInstance Instance => Manager.Find("main")!;

        public async ValueTask DisposeAsync()
        {
            Updater.Dispose();
            await Manager.StopAsync(CancellationToken.None);
            try { Directory.Delete(Root, true); } catch { /* 忽略 */ }
        }
    }

    private static string FakeGameDll => Path.Combine(AppContext.BaseDirectory, "FakeGame.dll");

    /// <summary>
    /// 构造测试环境：root/scpsl 为现有安装（version v1，build 100），root/steamcmd/steamcmd.sh 为假 SteamCMD。
    /// 假 SteamCMD 会把 force_install_dir 指向的目录改成 version=v2、build=<paramref name="newBuild"/>。
    /// </summary>
    private static Env Create(Action<LocalAdminOptions>? configure = null, string newBuild = "200", bool newVersionBroken = false, string? steamScriptBody = null)
    {
        string root = Path.Combine(Path.GetTempPath(), "qcha-update-" + Guid.NewGuid().ToString("N"));
        string live = Path.Combine(root, "scpsl");
        Directory.CreateDirectory(Path.Combine(live, "steamapps"));
        File.WriteAllText(Path.Combine(live, "version.txt"), "v1");
        File.WriteAllText(Path.Combine(live, "steamapps", "appmanifest_996560.acf"), "\"AppState\"\n{\n\t\"appid\"\t\t\"996560\"\n\t\"buildid\"\t\t\"100\"\n}\n");

        string exe = Path.Combine(live, OperatingSystem.IsWindows() ? "SCPSL.exe" : "SCPSL.x86_64");
        if (!OperatingSystem.IsWindows())
        {
            File.WriteAllText(exe, $"#!/bin/bash\nexec '{Environment.ProcessPath}' '{FakeGameDll}' \"$@\"\n");
            File.SetUnixFileMode(exe, (UnixFileMode)Convert.ToInt32("755", 8));
        }

        string steamDir = Path.Combine(root, "steamcmd");
        Directory.CreateDirectory(steamDir);
        string script = Path.Combine(steamDir, "steamcmd.sh");
        File.WriteAllText(script, steamScriptBody ??
            "#!/bin/bash\n" +
            $"printf '%s\\n' \"$@\" > '{Path.Combine(steamDir, "args.txt")}'\n" +
            "dir=\"$2\"\n" +
            "printf '\\033[0m Update state (0x61) downloading, progress: 42.00 (1 / 2)\\n'\n" +
            "echo v2 > \"$dir/version.txt\"\n" +
            $"printf '\"AppState\"\\n{{\\n\\t\"buildid\"\\t\\t\"{newBuild}\"\\n}}\\n' > \"$dir/steamapps/appmanifest_996560.acf\"\n" +
            (newVersionBroken ? "touch \"$dir/broken.txt\"\n" : "") +
            "printf \"\\033[0mSuccess! App '996560' fully installed.\\n\"\n" +
            "exit 0\n");

        var options = new LocalAdminOptions
        {
            Enabled = true,
            Mode = "Embedded",
            WriteLogFiles = false,
            SteamCmdPath = steamDir,
            UpdateHealthCheckSeconds = 20,
            Servers =
            {
                new LocalServerDefinition
                {
                    Id = "main",
                    Name = "主服",
                    ExecutablePath = exe,
                    GamePort = 7777,
                    GracefulStopTimeoutSeconds = 5,
                    RestartOnCrash = false,
                },
            },
        };
        configure?.Invoke(options);

        var opts = Options.Create(options);
        var manager = new LocalAdminManager(opts, NullLoggerFactory.Instance, NullLogger<LocalAdminManager>.Instance, new TestHostEnvironment(root));
        manager.StartAsync(CancellationToken.None).GetAwaiter().GetResult();
        var updater = new ServerUpdateService(manager, opts, NullLogger<ServerUpdateService>.Instance);
        return new Env { Manager = manager, Updater = updater, Root = root, Live = live };
    }

    [Fact]
    public async Task FourServersCanShareOnePluginAndKeepTwoIndependentCopies()
    {
        await using var env = Create(options =>
        {
            var game = options.Servers.First().ExecutablePath;
            options.LabApiDirectory = Path.GetDirectoryName(game)!;
            for (int i = 2; i <= 4; i++)
                options.Servers.Add(new LocalServerDefinition
                    { Id = $"server{i}", Name = $"{i}服", ExecutablePath = game, GamePort = 7776 + i });
        });
        var managed = Directory.CreateDirectory(Path.Combine(env.Live, "SCPSL_Data", "Managed"));
        File.WriteAllText(Path.Combine(managed.FullName, "LabApi.dll"), "");
        foreach (var scope in new[] { "global", "7779", "7780" })
        {
            var folder = Directory.CreateDirectory(Path.Combine(env.Live, "plugins", scope));
            File.Copy(typeof(ServerUpdateService).Assembly.Location, Path.Combine(folder.FullName, "Server_Qcha.dll"));
            if (scope != "global")
                File.WriteAllText(Path.Combine(env.Live, $"LabApi-{scope}.yml"), "plugin_paths: [$port]");
        }
        var plugins = env.Updater.Plugins();
        Assert.Equal(3, plugins.Length);
        Assert.All(plugins, p => Assert.Null(p.Error));
        Assert.Equal("全局共享 · 主服、2服", Assert.Single(plugins, p => p.Global).Name);
        Assert.Equal(new[] { "server3", "server4" }, plugins.Where(p => !p.Global).Select(p => p.Id).Order());
    }

    [Fact]
    public async Task GlobalPluginIsListedOnceAndRejectsDuplicatePortInstall()
    {
        await using var env = Create(options =>
        {
            var game = options.Servers.First().ExecutablePath;
            options.LabApiDirectory = Path.GetDirectoryName(game)!;
            options.Servers.Add(new LocalServerDefinition { Id = "second", Name = "副服", ExecutablePath = game, GamePort = 7778 });
        });
        var managed = Directory.CreateDirectory(Path.Combine(env.Live, "SCPSL_Data", "Managed"));
        File.WriteAllText(Path.Combine(managed.FullName, "LabApi.dll"), "");
        void Install(string scope)
        {
            var folder = Directory.CreateDirectory(Path.Combine(env.Live, "plugins", scope));
            File.Copy(typeof(ServerUpdateService).Assembly.Location, Path.Combine(folder.FullName, "Server_Qcha.dll"));
        }
        Install("global");
        var shared = Assert.Single(env.Updater.Plugins());
        Assert.True(shared.Global);
        Assert.Null(shared.Error);
        Assert.Contains("副服", shared.Name);
        var plugin = Path.Combine(env.Live, "plugins", "global", "Server_Qcha.dll");
        var source = Path.Combine(env.Root, "package");
        Directory.CreateDirectory(Path.Combine(source, "dependencies"));
        File.WriteAllText(Path.Combine(source, "dependencies", "0Harmony.dll"), "dependency");
        File.WriteAllText(Path.Combine(source, "Server_Qcha.dll"), "replacement");
        var changed = new List<(string Target, string? Backup)>();
        ServerUpdateService.CopyPlugin(source, new(env.Live, plugin, true, "global", Path.Combine(env.Live, "dependencies", "global")), env.Root, changed);
        Assert.Equal(2, changed.Count);
        Assert.Equal("replacement", File.ReadAllText(plugin));
        Assert.Equal("dependency", File.ReadAllText(Path.Combine(env.Live, "dependencies", "global", "0Harmony.dll")));
        Assert.Equal(File.ReadAllBytes(typeof(ServerUpdateService).Assembly.Location),
            File.ReadAllBytes(Path.Combine(env.Root, "plugin-backup", "global", "Server_Qcha.dll")));
        Install("7777");
        Assert.Contains(env.Updater.Plugins(), p => p.Error?.Contains("重复安装") == true);
        Assert.All(env.Updater.Plugins(), p => Assert.NotNull(p.Error));
        File.Copy(typeof(ServerUpdateService).Assembly.Location, plugin, true);
        File.WriteAllText(Path.Combine(env.Live, "LabApi-7777.yml"), "plugin_paths:\n- $port\n");
        var mixed = env.Updater.Plugins();
        Assert.Equal(2, mixed.Length);
        Assert.All(mixed, p => Assert.Null(p.Error));
        Assert.Equal("全局共享 · 副服", Assert.Single(mixed, p => p.Global).Name);
        Assert.Equal("main", Assert.Single(mixed, p => !p.Global).Id);
        Install("team");
        string Config(int port) => Path.Combine(env.Live, $"LabApi-{port}.yml");
        const string team = "plugin_paths: [team]\ndependency_paths: [libs]";
        File.WriteAllText(Config(7777), team);
        File.WriteAllText(Config(7778), team);
        var custom = Assert.Single(env.Updater.Plugins());
        Assert.Equal("labapi:team", custom.Id);
        Assert.Null(custom.Error);
        File.WriteAllText(Config(7778), team.Replace("libs", "other"));
        Assert.Contains("依赖目录不一致", Assert.Single(env.Updater.Plugins()).Error);
        File.WriteAllText(Config(7778), "plugin_paths: [$port]\ndependency_paths: [libs]");
        Install("7778");
        Assert.All(env.Updater.Plugins(), p => Assert.Contains("同一依赖目录", p.Error));
        File.WriteAllText(Config(7778), "plugin_paths: [");
        var broken = env.Updater.Plugins();
        Assert.Null(Assert.Single(broken, p => p.Id == "main").Error);
        Assert.NotNull(Assert.Single(broken, p => p.Id == "second").Error);
    }

    private static async Task<LocalUpdateStatus> WaitAsync(ServerUpdateService updater, Func<LocalUpdateStatus, bool> until, int seconds = 60)
    {
        LocalUpdateStatus? status = null;
        for (int i = 0; i < seconds * 10; i++)
        {
            status = updater.GetStatus("main")!;
            if (until(status))
                return status;
            await Task.Delay(100);
        }

        throw new TimeoutException($"等待超时，当前状态 {status?.State}：\n" + string.Join("\n", status?.Lines.Select(l => l.Text) ?? Array.Empty<string>()));
    }

    private static Task<LocalUpdateStatus> WaitDoneAsync(ServerUpdateService updater, int seconds = 60) =>
        WaitAsync(updater, s => !s.Active, seconds);

    private static async Task StartGameAsync(Env env)
    {
        Assert.True(env.Instance.Start().Success);
        for (int i = 0; i < 100 && env.Instance.GetStatus().HeartbeatStatus != "active"; i++)
            await Task.Delay(100);
        Assert.Equal("active", env.Instance.GetStatus().HeartbeatStatus);
    }

    private static string ConsoleText(Env env) =>
        string.Join("\n", env.Instance.ReadLines(0, 5000, out _, out _, out _).Select(l => l.Text));

    // ==================== 纯函数 ====================

    [Fact]
    public void BuildArguments_MatchesSteamCmdSyntax()
    {
        var args = ServerUpdateService.BuildSteamCmdArguments("/srv/scpsl", 996560, "beta", validate: true);
        Assert.Equal(new[] { "+force_install_dir", "/srv/scpsl", "+login", "anonymous", "+app_update", "996560", "-beta", "beta", "validate", "+quit" }, args);

        var publicArgs = ServerUpdateService.BuildSteamCmdArguments("/srv/scpsl", 996560, null, validate: false);
        Assert.Equal(new[] { "+force_install_dir", "/srv/scpsl", "+login", "anonymous", "+app_update", "996560", "+quit" }, publicArgs);
    }

    [Fact]
    public void CleanLine_StripsAnsiFromRealSteamCmdOutput()
    {
        Assert.Equal("Success! App '996560' fully installed.", ServerUpdateService.CleanLine("\u001b[0mSuccess! App '996560' fully installed."));
        Assert.Equal("Unloading Steam API...OK", ServerUpdateService.CleanLine("\u001b[0mUnloading Steam API...\u001b[0mOK\r"));
    }

    [Fact]
    public void NormalizeMode_AcceptsKnownValues()
    {
        Assert.Equal("auto", ServerUpdateService.NormalizeMode(null, out _));
        Assert.Equal("roundEnd", ServerUpdateService.NormalizeMode("RoundEnd", out _));
        Assert.Equal("now", ServerUpdateService.NormalizeMode("now", out _));
        ServerUpdateService.NormalizeMode("whenever", out var err);
        Assert.NotNull(err);
    }

    [Fact]
    public void CanSwapDirectories_RequiresExecutableInsideInstallDir()
    {
        string root = Path.GetTempPath();
        var def = new LocalServerDefinition { ExecutablePath = Path.Combine(root, "a", "SCPSL.x86_64") };
        Assert.True(ServerUpdateService.CanSwapDirectories(def, Path.Combine(root, "a"), out _));
        Assert.False(ServerUpdateService.CanSwapDirectories(def, Path.Combine(root, "b"), out var problem));
        Assert.NotNull(problem);
    }

    // ==================== 预检 ====================

    [Fact]
    public void VersionQuery_ReadsRequestedBranchFromSteamAppInfo()
    {
        const string output = """
            Steam Console Client
            AppID : 996560, change number : 42
            "996560"
            {
                "common" { "buildid" "999" }
                "depots"
                {
                    "branches"
                    {
                        "public" { "buildid" "100" }
                        "beta-test" { "buildid" "200" "pwdrequired" "1" }
                        "private" { "pwdrequired" "1" }
                    }
                }
            }
            """;
        Assert.Equal("100", ServerUpdateService.ReadBranchBuildId(output, 996560, "public"));
        Assert.Equal("200", ServerUpdateService.ReadBranchBuildId(output, 996560, "beta-test"));
        Assert.Null(ServerUpdateService.ReadBranchBuildId(output, 996560, "unknown"));
        Assert.Equal(new SteamBranch[] { new("public", "100", false), new("beta-test", "200", true),
            new("private", null, true) }, ServerUpdateService.ReadBranches(output, 996560));
        var args = ServerUpdateService.BuildSteamCmdArguments("dir", 996560, "beta-test", true, "test pass");
        Assert.Equal(new[] { "-beta", "beta-test", "-betapassword", "test pass", "validate", "+quit" }, args.Skip(6));
    }

    [Fact]
    public async Task Schedule_SavesBranchWithoutReturningPassword()
    {
        await using var env = Create();
        Assert.False(env.Updater.AddSchedule(new(["main"], "12:00", null, "auto", true, "bad branch"), null).Success);
        Assert.True(env.Updater.AddSchedule(new(["main"], "12:00", null, "auto", true, "preview", "test-pass"), null).Success);
        var response = env.Updater.GetSchedules();
        Assert.Equal("preview", Assert.Single(response.Schedules).BetaBranch);
        Assert.DoesNotContain("test-pass", JsonSerializer.Serialize(response));
        string path = Path.Combine(Path.GetDirectoryName(env.Manager.ConfigPath)!, "localadmin-update-schedules.json");
        Assert.Equal("test-pass", Assert.Single(JsonSerializer.Deserialize<LocalUpdateSchedule[]>(File.ReadAllText(path))!).BetaPassword);
    }

    private static string SharedFile(Env env, string build, string name) =>
        Path.Combine(Path.GetDirectoryName(env.Manager.ConfigPath)!, "localadmin-backups", "996560-" + build, "files", name);

    [Fact]
    public async Task Rollback_SharesBuildPreservesDifferencesAndExpiresUnusedFiles()
    {
        string second = "";
        await using var env = Create(options =>
        {
            var exe = options.Servers[0].ExecutablePath;
            string first = Path.GetDirectoryName(exe)!;
            second = first + "-other";
            Directory.CreateDirectory(Path.Combine(second, "steamapps"));
            File.WriteAllText(Path.Combine(second, "version.txt"), "v1");
            File.WriteAllText(Path.Combine(second, "steamapps", "appmanifest_996560.acf"), "\"buildid\" \"100\"");
            options.Servers.Add(new LocalServerDefinition { Id = "second", Name = "二服", GamePort = 7778,
                ExecutablePath = Path.Combine(second, Path.GetFileName(exe)) });
            foreach (string live in new[] { first, second })
            {
                File.WriteAllText(Path.Combine(live, "custom.txt"), live);
                string backup = ServerUpdateService.RollbackPathFor(live);
                ServerUpdateService.CopyDirectory(live, backup);
                File.WriteAllText(Path.Combine(backup, "steamapps", "appmanifest_996560.acf"), "\"buildid\" \"90\"");
                File.WriteAllText(Path.Combine(backup, "version.txt"), "old");
            }
        });
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        async Task Rollback(string id)
        {
            Assert.True(env.Updater.Rollback(id, null).Success);
            while (env.Manager.Find(id)!.UpdateInProgress) await Task.Delay(20, limit.Token);
            var status = env.Updater.GetStatus(id)!;
            Assert.True(status.State == "succeeded", status.Error);
        }
        await Rollback("main");
        await Rollback("second");
        string shared = SharedFile(env, "100", "version.txt");
        Assert.Equal("v1", File.ReadAllText(shared));
        foreach (string live in new[] { env.Live, second })
            Assert.False(File.Exists(Path.Combine(ServerUpdateService.RollbackPathFor(live), "version.txt")));
        await Rollback("second");
        Assert.Equal(second, File.ReadAllText(Path.Combine(second, "custom.txt")));
        Assert.Equal("v1", File.ReadAllText(Path.Combine(second, "version.txt")));
        Assert.True(File.Exists(shared));
        string expired = ServerUpdateService.RollbackPathFor(env.Live);
        Directory.SetLastWriteTimeUtc(expired, DateTime.UtcNow.AddDays(-8));
        await env.Updater.StartAsync(default);
        try
        {
            while (File.Exists(shared)) await Task.Delay(20, limit.Token);
            Assert.False(Directory.Exists(expired));
            Assert.True(env.Updater.GetStatus("second")!.RollbackAvailable);
        }
        finally { await env.Updater.StopAsync(default); }
    }

    [Fact]
    public async Task SharedDirectory_RejectsAnUpdateWhileSiblingOwnsIt()
    {
        await using var env = Create(options =>
        {
            var main = options.Servers[0];
            options.Servers.Add(new LocalServerDefinition
            {
                Id = "second",
                Name = "二服",
                GamePort = 7778,
                ExecutablePath = main.ExecutablePath,
                InstallDirectory = Path.Combine(Path.GetDirectoryName(main.ExecutablePath)!, "."),
            });
            if (OperatingSystem.IsWindows())
                File.WriteAllText(Path.Combine(options.SteamCmdPath, "steamcmd.exe"), "");
        });
        var second = env.Manager.Find("second")!;
        Assert.Contains("二服", env.Updater.GetStatus("main")!.SharedInstallServers!);
        Assert.True(second.TryBeginUpdate());
        try
        {
            var result = env.Updater.StartUpdate("main", null, null);
            Assert.False(result.Success);
            Assert.Contains("二服", result.Error);
            Assert.False(env.Instance.UpdateInProgress);
        }
        finally { second.EndUpdate(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedDirectory_SwitchesOnlySelectedServerAtRoundEnd(bool broken)
    {
        if (OperatingSystem.IsWindows())
            return;

        await using var env = Create(options =>
        {
            var main = options.Servers[0];
            options.Servers.Add(new LocalServerDefinition
            {
                Id = "second",
                Name = "二服",
                GamePort = 7778,
                ExecutablePath = main.ExecutablePath,
                GracefulStopTimeoutSeconds = 5,
            });
        }, newVersionBroken: broken);
        var second = env.Manager.Find("second")!;
        await StartGameAsync(env);
        int oldPid = env.Instance.GetStatus().ProcessId!.Value;
        Assert.True(second.Start().Success);
        int siblingPid = second.GetStatus().ProcessId!.Value;

        var request = new LocalUpdateRequest(Mode: "roundEnd", Validate: true);
        var start = env.Updater.StartUpdate("main", request, "tester");
        Assert.True(start.Success, start.Error);
        var waiting = await WaitAsync(env.Updater, status =>
            status.Lines.Any(line => line.Text.StartsWith("已设置：本回合结束后重启服务器")) || !status.Active);
        Assert.Equal("pending", waiting.State);
        Assert.Equal(oldPid, env.Instance.GetStatus().ProcessId);
        Assert.Equal(siblingPid, second.GetStatus().ProcessId);
        Assert.False(second.StartBlocked);

        await env.Instance.SendConsoleAsync("roundrestart", CancellationToken.None);
        var done = await WaitDoneAsync(env.Updater);
        Assert.True(done.State == (broken ? "rolledback" : "succeeded"),
            done.Error + "\n" + string.Join("\n", done.Lines.Select(line => line.Text)));
        Assert.Equal("roundRestart", done.TriggerReason);
        Assert.Equal(broken ? "100" : "200", done.LiveBuildId);
        Assert.NotEqual(oldPid, env.Instance.GetStatus().ProcessId);
        Assert.Equal(siblingPid, second.GetStatus().ProcessId);
        Assert.Equal("v1", File.ReadAllText(Path.Combine(env.Live, "version.txt")).Trim());
        Assert.False(Directory.Exists(ServerUpdateService.StagingPathFor(env.Live)));

        var store = new LocalServerStore(env.Root, NullLogger.Instance);
        var saved = store.TryLoad(out string? error);
        Assert.Null(error);
        var selected = Assert.Single(saved!, server => server.Id == "main");
        Assert.NotEqual(env.Live, selected.InstallDirectory);
        Assert.Equal(selected.InstallDirectory, selected.WorkingDirectory);
        Assert.Equal(selected.ExecutablePath, env.Instance.Definition.ExecutablePath);
        Assert.Equal(broken ? "v1" : "v2", File.ReadAllText(Path.Combine(selected.InstallDirectory, "version.txt")).Trim());
        var untouched = Assert.Single(saved!, server => server.Id == "second");
        Assert.Equal(env.Live, Path.GetDirectoryName(untouched.ExecutablePath));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BatchUpdate_WaitsForPreviousSharedServerAndCanCancelQueuedWork(bool cancel)
    {
        if (OperatingSystem.IsWindows())
            return;

        await using var env = Create(options =>
        {
            options.Servers.Add(new LocalServerDefinition
            {
                Id = "second",
                Name = "二服",
                GamePort = 7778,
                ExecutablePath = options.Servers[0].ExecutablePath,
                GracefulStopTimeoutSeconds = 5,
            });
        });
        var second = env.Manager.Find("second")!;
        await StartGameAsync(env);
        Assert.True(second.Start().Success);
        int siblingPid = second.GetStatus().ProcessId!.Value;
        var request = new LocalUpdateBatchRequest(["main", "second", "MAIN"], new LocalUpdateRequest(Mode: "roundEnd", Validate: true));
        var batch = env.Updater.StartBatch(request, "tester");
        Assert.True(batch.Success, batch.Error);
        Assert.Equal(2, batch.Status!.Items.Count);
        Assert.False(env.Updater.StartBatch(request, "tester").Success);

        var first = await WaitAsync(env.Updater, status =>
            status.Lines.Any(line => line.Text.StartsWith("已设置：本回合结束后重启服务器")));
        Assert.Equal("pending", first.State);
        Assert.Equal("batchQueued", env.Updater.GetBatchStatus().Items[1].State);
        Assert.Equal(siblingPid, second.GetStatus().ProcessId);
        if (cancel)
            Assert.True(env.Updater.CancelBatch(batch.Status.Id!.Value).Success);

        await env.Instance.SendConsoleAsync("roundrestart", CancellationToken.None);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        if (!cancel)
        {
            while (!env.Updater.GetStatus("second")!.Lines.Any(line => line.Text.StartsWith("已设置：本回合结束后重启服务器")))
                await Task.Delay(100, deadline.Token);
            Assert.Equal("succeeded", env.Updater.GetBatchStatus().Items[0].State);
            Assert.Equal(siblingPid, second.GetStatus().ProcessId);
            await second.SendConsoleAsync("roundrestart", deadline.Token);
        }

        while (env.Updater.GetBatchStatus().Active)
            await Task.Delay(100, deadline.Token);
        Assert.Equal(new[] { "succeeded", cancel ? "canceled" : "succeeded" },
            env.Updater.GetBatchStatus().Items.Select(item => item.State));
        Assert.Equal(cancel ? "100" : "200", env.Updater.GetStatus("second")!.LiveBuildId);
    }

    [Fact]
    public async Task ScheduledBranch_RequiresPasswordAndInstallsSelectedBuild()
    {
        if (OperatingSystem.IsWindows()) return;
        const string script = """
            #!/bin/bash
            if [ "$1" = "+login" ]; then
              echo '"996560" { "depots" { "branches" { "public" { "buildid" "100" } "preview" { "pwdrequired" "1" "buildid" "90" } } } }'
              exit 0
            fi
            echo "$@"
            [ "$7 $8 $9 ${10}" = "-beta preview -betapassword sample-code" ] || exit 1
            echo '"AppState" { "buildid" "90" }' > "$2/steamapps/appmanifest_996560.acf"
            echo "Success! App '996560' fully installed."
            """;
        await using var env = Create(steamScriptBody: script.Replace("\r", "") + "\n");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        env.Updater.GetStatus("main", "public");
        while (env.Updater.GetStatus("main")!.Version?.Checking == true)
            await Task.Delay(50, timeout.Token);
        var request = new LocalUpdateScheduleRequest(["main"], "00:00", null, "auto", true, "preview");
        Assert.False(env.Updater.AddSchedule(request, null).Success);
        var entry = new LocalUpdateSchedule(Guid.NewGuid(), ["main"], "00:00", null, "auto", true, null,
            DateTimeOffset.Now.AddDays(-1), BetaBranch: "preview", BetaPassword: "sample-code");
        string dir = Path.GetDirectoryName(env.Manager.ConfigPath)!;
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "localadmin-update-schedules.json"), JsonSerializer.Serialize(new[] { entry }));
        await env.Updater.StartAsync(default);
        try
        {
            while (Assert.Single(env.Updater.GetSchedules().Schedules).LastRunAt is null)
                await Task.Delay(100, timeout.Token);
            var status = env.Updater.GetStatus("main")!;
            Assert.Equal("90", status.LiveBuildId);
            Assert.DoesNotContain("sample-code", JsonSerializer.Serialize(status));
        }
        finally { await env.Updater.StopAsync(default); }
    }

    [Theory]
    [InlineData(false, true, "100", "current")]
    [InlineData(false, true, "200", "succeeded")]
    [InlineData(true, false, "200", "available")]
    [InlineData(true, true, "200", "succeeded")]
    public async Task ScheduledCheck_UpdatesOnlyWhenConfiguredAndSteamHasNewerBuild(
        bool daily, bool autoUpdate, string remoteBuild, string expected)
    {
        if (OperatingSystem.IsWindows())
            return;

        string script = $$"""
            #!/bin/bash
            if [ "$1" = "+login" ]; then
              echo '"996560" { "depots" { "branches" { "public" { "buildid" "{{remoteBuild}}" } } } }'
              exit 0
            fi
            echo v2 > "$2/version.txt"
            echo '"AppState" { "buildid" "{{remoteBuild}}" }' > "$2/steamapps/appmanifest_996560.acf"
            echo "Success! App '996560' fully installed."
            """.Replace("\r", "");
        await using var env = Create(steamScriptBody: script + "\n");
        string path = Path.Combine(Path.GetDirectoryName(env.Manager.ConfigPath)!, "localadmin-update-schedules.json");
        if (daily)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var schedule = new LocalUpdateSchedule(Guid.NewGuid(), ["main"], "00:00", null, "auto",
                autoUpdate, "tester", DateTimeOffset.Now.AddDays(-1));
            File.WriteAllText(path, JsonSerializer.Serialize(new[] { schedule }));
        }
        else
        {
            var appointment = DateTimeOffset.UtcNow.AddSeconds(1);
            Assert.True(env.Updater.AddSchedule(new(["main"], null, appointment, "auto"), "tester").Success);
            await Task.Delay(TimeSpan.FromSeconds(1.1));
        }

        await env.Updater.StartAsync(CancellationToken.None);
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            while (Assert.Single(env.Updater.GetSchedules().Schedules).LastRunAt is null)
                await Task.Delay(100, timeout.Token);

            var saved = Assert.Single(JsonSerializer.Deserialize<LocalUpdateSchedule[]>(File.ReadAllText(path))!);
            Assert.NotNull(saved.LastRunAt);
            Assert.Equal(expected, Assert.Single(saved.Results!).State);
            Assert.Equal(expected == "succeeded" ? "200" : "100", env.Updater.GetStatus("main")!.LiveBuildId);
            Assert.Equal(expected == "succeeded", env.Updater.GetBatchStatus().Id.HasValue);
        }
        finally
        {
            await env.Updater.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task StartUpdate_MissingSteamCmd_FailsWithClearMessage()
    {
        await using var env = Create(o => o.SteamCmdPath = "/nonexistent/steamcmd.sh");
        var result = env.Updater.StartUpdate("main", new LocalUpdateRequest(), "tester");
        Assert.False(result.Success);
        Assert.Contains("SteamCMD", result.Error);
        Assert.False(result.Status!.SteamCmdFound);
        Assert.False(env.Instance.UpdateInProgress);
    }

    [Fact]
    public async Task StartUpdate_UnknownServerAndInvalidBranch_Rejected()
    {
        await using var env = Create();
        Assert.False(env.Updater.StartUpdate("nope", null, null).Success);
        Assert.Null(env.Updater.GetStatus("nope"));

        var def = env.Instance.Definition;
        Assert.Null(env.Updater.ResolveBranch("public", def, out var e1));
        Assert.Null(e1);
        Assert.Equal("beta", env.Updater.ResolveBranch("beta", def, out _));
        env.Updater.ResolveBranch("bad branch; rm -rf", def, out var e2);
        Assert.NotNull(e2);
    }

    // ==================== 已停止：暂存切换 + 手动回滚 ====================

    [Fact]
    public async Task StoppedServer_StagedUpdate_SwapsAndKeepsRollback()
    {
        if (OperatingSystem.IsWindows())
            return;

        await using var env = Create();
        var start = env.Updater.StartUpdate("main", new LocalUpdateRequest(BetaBranch: "beta"), "tester");
        Assert.True(start.Success, start.Error);
        Assert.False(env.Updater.StartUpdate("main", null, "tester").Success);   // 同一台不允许并发

        var status = await WaitDoneAsync(env.Updater);
        Assert.Equal("succeeded", status.State);
        Assert.Equal("staged", status.Mode);
        Assert.Equal("200", status.LiveBuildId);
        Assert.Equal("200", status.StagedBuildId);
        Assert.Equal(42.0, status.ProgressPercent);
        Assert.Contains(status.Lines, l => l.Text == "[SteamCMD] Success! App '996560' fully installed.");

        string[] passed = File.ReadAllLines(Path.Combine(env.Root, "steamcmd", "args.txt"));
        Assert.Equal(ServerUpdateService.StagingPathFor(env.Live), passed[1]);
        Assert.Equal(new[] { "-beta", "beta" }, passed[6..8]);

        Assert.Equal("v2", File.ReadAllText(Path.Combine(env.Live, "version.txt")).Trim());
        Assert.Equal("v1", File.ReadAllText(SharedFile(env, "100", "version.txt")).Trim());
        Assert.False(Directory.Exists(ServerUpdateService.StagingPathFor(env.Live)));
        Assert.True(File.GetUnixFileMode(env.Instance.Definition.ExecutablePath).HasFlag(UnixFileMode.UserExecute));
        Assert.True(status.RollbackAvailable);
        Assert.False(env.Instance.Running);

        // 手动回滚：切回 v1，v2 变成新的回滚目录
        Assert.True(env.Updater.Rollback("main", "tester").Success);
        var rb = await WaitDoneAsync(env.Updater);
        Assert.Equal("succeeded", rb.State);
        Assert.Equal("100", rb.LiveBuildId);
        Assert.Equal("v1", File.ReadAllText(Path.Combine(env.Live, "version.txt")).Trim());
        Assert.Equal("v2", File.ReadAllText(SharedFile(env, "200", "version.txt")).Trim());
    }

    [Fact]
    public async Task SteamCmdStuckAppState_RetriesAfterResettingManifest()
    {
        if (OperatingSystem.IsWindows())
            return;

        const string script = """
            #!/bin/bash
            if [ -f "$2/steamapps/appmanifest_996560.acf" ]; then
              echo "Error! App '996560' state is 0x6 after update job."
              exit 8
            fi
            echo v2 > "$2/version.txt"
            printf '"AppState"\\n{\\n\\t"buildid"\\t\\t"200"\\n}\\n' > "$2/steamapps/appmanifest_996560.acf"
            echo "Success! App '996560' fully installed."
            """;
        await using var env = Create(steamScriptBody: script + "\\n");

        var start = env.Updater.StartUpdate("main", null, "tester");
        Assert.True(start.Success, start.Error);
        var done = await WaitDoneAsync(env.Updater);

        Assert.Equal("succeeded", done.State);
        Assert.Equal("200", done.LiveBuildId);
        Assert.Contains(done.Lines, line => line.Text.Contains("state is 0x6", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(done.Lines, line => line.Text.Contains("正在重试一次", StringComparison.Ordinal));
        Assert.Equal("v2", File.ReadAllText(Path.Combine(env.Live, "version.txt")).Trim());
        Assert.False(Directory.Exists(ServerUpdateService.StagingPathFor(env.Live)));
    }

    [Fact]
    public async Task SteamCmdStuckAppState_FailureLeavesRunningServerAndLiveFilesUntouched()
    {
        if (OperatingSystem.IsWindows())
            return;

        const string script = """
            #!/bin/bash
            echo "Error! App '996560' state is 0x6 after update job."
            exit 8
            """;
        await using var env = Create(steamScriptBody: script + "\\n");
        await StartGameAsync(env);
        int oldPid = env.Instance.GetStatus().ProcessId!.Value;

        Assert.True(env.Updater.StartUpdate("main", null, "tester").Success);
        var done = await WaitDoneAsync(env.Updater);

        Assert.Equal("failed", done.State);
        Assert.Equal(8, done.ExitCode);
        Assert.Contains("state is 0x6", done.Error, StringComparison.OrdinalIgnoreCase);
        Assert.True(env.Instance.GetStatus().Running);
        Assert.Equal(oldPid, env.Instance.GetStatus().ProcessId);
        Assert.Equal("v1", File.ReadAllText(Path.Combine(env.Live, "version.txt")).Trim());
        Assert.Equal("100", ServerUpdateService.ReadBuildId(env.Live, 996560));
        Assert.False(Directory.Exists(ServerUpdateService.StagingPathFor(env.Live)));
    }

    [Fact]
    public async Task SteamCmdSuccessTextWithNonZeroExit_FailsAndLeavesLiveUntouched()
    {
        if (OperatingSystem.IsWindows())
            return;

        const string script = """
            #!/bin/bash
            echo "Success! App '996560' fully installed."
            echo "Error! App '996560' state is 0x6 after update job."
            exit 8
            """;
        await using var env = Create(steamScriptBody: script + "\\n");

        Assert.True(env.Updater.StartUpdate("main", null, "tester").Success);
        var done = await WaitDoneAsync(env.Updater);

        Assert.Equal("failed", done.State);
        Assert.Equal(8, done.ExitCode);
        Assert.Contains("state is 0x6", done.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("v1", File.ReadAllText(Path.Combine(env.Live, "version.txt")).Trim());
        Assert.Equal("100", ServerUpdateService.ReadBuildId(env.Live, 996560));
        Assert.False(Directory.Exists(ServerUpdateService.StagingPathFor(env.Live)));
    }

    [Fact]
    public async Task SteamCmdReportsError_FailsAndLeavesLiveUntouched()
    {
        if (OperatingSystem.IsWindows())
            return;

        await using var env = Create(steamScriptBody: "#!/bin/bash\necho \"ERROR! Failed to install app '996560' (No subscription)\"\nexit 8\n");
        Assert.True(env.Updater.StartUpdate("main", null, null).Success);
        var status = await WaitDoneAsync(env.Updater);
        Assert.Equal("failed", status.State);
        Assert.Equal(8, status.ExitCode);
        Assert.Contains("No subscription", status.Error);
        Assert.Equal("v1", File.ReadAllText(Path.Combine(env.Live, "version.txt")).Trim());
        Assert.False(Directory.Exists(ServerUpdateService.StagingPathFor(env.Live)));
    }

    // ==================== 运行中：回合结束切换 ====================

    [Fact]
    public async Task RunningServer_RoundEnd_SwitchesOnRoundRestart()
    {
        if (OperatingSystem.IsWindows())
            return;

        await using var env = Create();
        await StartGameAsync(env);
        int oldPid = env.Instance.GetStatus().ProcessId!.Value;

        Assert.True(env.Updater.StartUpdate("main", new LocalUpdateRequest(Mode: "roundEnd"), "tester").Success);
        var pending = await WaitAsync(env.Updater, s => s.State == "pending" || !s.Active);
        Assert.Equal("pending", pending.State);
        Assert.NotNull(pending.PendingDeadline);
        await WaitAsync(env.Updater, s => s.Lines.Any(l => l.Text.Contains("restartnextround")));

        // 等待期间服务器继续以旧版本运行
        Assert.True(env.Instance.Running);
        Assert.Equal(oldPid, env.Instance.GetStatus().ProcessId);
        Assert.Contains("Server WILL restart after next round", ConsoleText(env));

        // 模拟回合结束：游戏按 restartnextround 退出 → 切换 → 以新版本启动
        await env.Instance.SendConsoleAsync("roundrestart", CancellationToken.None);
        var done = await WaitDoneAsync(env.Updater);
        Assert.True(done.State == "succeeded", done.Error + "\n" + string.Join("\n", done.Lines.Select(l => l.Text)));
        Assert.Equal("roundRestart", done.TriggerReason);
        Assert.True(env.Instance.Running);
        Assert.NotEqual(oldPid, env.Instance.GetStatus().ProcessId);
        Assert.Equal("v2", File.ReadAllText(Path.Combine(env.Live, "version.txt")).Trim());
        Assert.Contains("[FakeGame] version=v2", ConsoleText(env));
        Assert.Null(env.Instance.ExitInterceptor);
    }

    [Fact]
    public async Task RunningServer_Auto_WhenIdle_AppliesImmediately()
    {
        if (OperatingSystem.IsWindows())
            return;

        await using var env = Create();
        await StartGameAsync(env);
        await env.Instance.SendConsoleAsync("idle", CancellationToken.None);
        for (int i = 0; i < 50 && !env.Instance.IsIdle; i++)
            await Task.Delay(100);
        Assert.True(env.Instance.IsIdle);

        Assert.True(env.Updater.StartUpdate("main", new LocalUpdateRequest(), "tester").Success);
        var done = await WaitDoneAsync(env.Updater);
        Assert.True(done.State == "succeeded", done.Error + "\n" + ConsoleText(env));
        Assert.Equal("idle", done.TriggerReason);
        Assert.True(env.Instance.Running);
        Assert.Equal("v2", File.ReadAllText(Path.Combine(env.Live, "version.txt")).Trim());
    }

    [Fact]
    public async Task RunningServer_CancelPending_KeepsOldVersionRunning()
    {
        if (OperatingSystem.IsWindows())
            return;

        await using var env = Create();
        await StartGameAsync(env);
        int oldPid = env.Instance.GetStatus().ProcessId!.Value;

        Assert.True(env.Updater.StartUpdate("main", new LocalUpdateRequest(Mode: "roundEnd"), "tester").Success);
        await WaitAsync(env.Updater, s => s.State == "pending");
        await WaitAsync(env.Updater, s => s.Lines.Any(l => l.Text.Contains("等待当前回合结束")));

        Assert.True(env.Updater.CancelUpdate("main", "tester").Success);
        var done = await WaitDoneAsync(env.Updater);
        Assert.Equal("canceled", done.State);
        Assert.Contains("Server WON'T restart after next round", ConsoleText(env));
        Assert.Equal(oldPid, env.Instance.GetStatus().ProcessId);
        Assert.Equal("v1", File.ReadAllText(Path.Combine(env.Live, "version.txt")).Trim());
        Assert.False(Directory.Exists(ServerUpdateService.StagingPathFor(env.Live)));
        Assert.False(env.Instance.UpdateInProgress);
    }

    [Fact]
    public async Task RunningServer_ApplyNow_BrokenNewVersion_RollsBack()
    {
        if (OperatingSystem.IsWindows())
            return;

        await using var env = Create(newVersionBroken: true);
        await StartGameAsync(env);

        Assert.True(env.Updater.StartUpdate("main", new LocalUpdateRequest(Mode: "roundEnd"), "tester").Success);
        await WaitAsync(env.Updater, s => s.State == "pending");
        Assert.True(env.Updater.ApplyNow("main", "tester").Success);

        var done = await WaitDoneAsync(env.Updater);
        Assert.Equal("rolledback", done.State);
        Assert.Equal("forceNow", done.TriggerReason);
        Assert.Contains("回滚", done.Error);
        Assert.Equal("v1", File.ReadAllText(Path.Combine(env.Live, "version.txt")).Trim());
        Assert.False(Directory.Exists(env.Live + ServerUpdateService.FailedSuffix));

        for (int i = 0; i < 50 && env.Instance.GetStatus().HeartbeatStatus != "active"; i++)
            await Task.Delay(100);
        Assert.True(env.Instance.Running);
    }

    [Fact]
    public async Task RunningServer_SameBuild_UnchangedValidationDoesNotRestart()
    {
        if (OperatingSystem.IsWindows())
            return;

        await using var env = Create(steamScriptBody: "#!/bin/bash\nprintf '\\n' >> \"$2/steamapps/appmanifest_996560.acf\"\necho \"Success! App '996560' fully installed.\"\n");
        await StartGameAsync(env);
        int oldPid = env.Instance.GetStatus().ProcessId!.Value;

        Assert.True(env.Updater.StartUpdate("main", new LocalUpdateRequest(Mode: "roundEnd", Validate: true), "tester").Success);
        var done = await WaitDoneAsync(env.Updater);
        Assert.Equal("succeeded", done.State);
        Assert.Contains("已是最新版本", done.Message);
        Assert.Equal(oldPid, env.Instance.GetStatus().ProcessId);
        Assert.Equal("v1", File.ReadAllText(Path.Combine(env.Live, "version.txt")).Trim());
    }

    [Fact]
    public async Task RunningServer_SameBuild_ValidationRepairIsAppliedAtRoundEnd()
    {
        if (OperatingSystem.IsWindows())
            return;

        await using var env = Create(steamScriptBody: "#!/bin/bash\nprintf v2 > \"$2/version.txt\"\necho \"Success! App '996560' fully installed.\"\n");
        await StartGameAsync(env);
        int oldPid = env.Instance.GetStatus().ProcessId!.Value;

        Assert.True(env.Updater.StartUpdate("main", new LocalUpdateRequest(Mode: "roundEnd", Validate: true), "tester").Success);
        var pending = await WaitAsync(env.Updater, s => s.State == "pending" || !s.Active);
        Assert.Equal("pending", pending.State);
        await WaitAsync(env.Updater, s => s.Lines.Any(l => l.Text.Contains("restartnextround")));
        Assert.Equal("v1", File.ReadAllText(Path.Combine(env.Live, "version.txt")));
        await env.Instance.SendConsoleAsync("roundrestart", CancellationToken.None);

        var done = await WaitDoneAsync(env.Updater);
        Assert.True(done.State == "succeeded", done.Error);
        Assert.Equal("100", done.LiveBuildId);
        Assert.NotEqual(oldPid, env.Instance.GetStatus().ProcessId);
        Assert.Equal("v2", File.ReadAllText(Path.Combine(env.Live, "version.txt")));
    }

    [Fact]
    public async Task CrashAutoRestart_WhileStartBlocked_IsDeferredNotSpawned()
    {
        if (OperatingSystem.IsWindows())
            return;

        await using var env = Create(o => o.Servers[0].RestartOnCrash = true);
        await StartGameAsync(env);

        env.Instance.SetStartBlocked(true);              // 模拟「正在切换目录」
        await env.Instance.SendConsoleAsync("crash", CancellationToken.None);
        for (int i = 0; i < 60 && !ConsoleText(env).Contains("自动拉起推迟"); i++)
            await Task.Delay(100);

        Assert.Contains("自动拉起推迟到更新完成后", ConsoleText(env));
        Assert.False(env.Instance.Running);
        env.Instance.SetStartBlocked(false);
        Assert.True(env.Instance.ConsumeSuppressedAutoStart());
        Assert.False(env.Instance.ConsumeSuppressedAutoStart());
    }
}
