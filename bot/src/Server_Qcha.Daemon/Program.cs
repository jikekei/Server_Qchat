using System.Diagnostics;
using Microsoft.Extensions.Options;
using Server.Qcat.Configuration;
using Server.Qcat.LocalAdmin;
using Server.Qcat.LocalAdmin.Models;

AppDomain.CurrentDomain.UnhandledException += (s, e) =>
{
    Console.ForegroundColor = ConsoleColor.Red;
    Console.WriteLine($"\n[Daemon 致命错误] 守护进程遇到未处理异常：{e.ExceptionObject}");
    Console.ResetColor();
    Console.WriteLine("\n按任意键退出...");
    if (!Console.IsInputRedirected)
    {
        try { Console.ReadKey(); } catch { }
    }
};

string? hostUrl = Environment.GetEnvironmentVariable(ManagementHost.Parent);
bool worker = hostUrl != null;
const string MutexName = @"Local\Server_Qcha_Daemon_SingleInstance";
Mutex? singleInstanceMutex = null;
if (!worker) try
{
    singleInstanceMutex = new Mutex(true, MutexName, out bool isNewInstance);
    if (!isNewInstance)
    {
        Console.ForegroundColor = ConsoleColor.Yellow;
        Console.WriteLine("【提示】检测到 Server_Qcha.Daemon 已经在后台运行中，无需重复启动。本实例自动退出。");
        Console.ResetColor();
        return;
    }
}
catch
{
    // 忽略非特权环境互斥体创建失败
}

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);
builder.Configuration.AddEnvironmentVariables();
builder.Configuration.AddCommandLine(args);

// 确保 data/ 目录存在并完成迁移
string contentRoot = builder.Environment.ContentRootPath;
if (!worker) DataDirectoryManager.EnsureDataDirectoryAndMigrate(contentRoot);

// 配置 LocalAdmin
builder.Services.Configure<LocalAdminOptions>(builder.Configuration.GetSection("LocalAdmin"));
var localAdminConfig = builder.Configuration.GetSection("LocalAdmin").Get<LocalAdminOptions>() ?? new LocalAdminOptions();

string listenUri = string.IsNullOrWhiteSpace(localAdminConfig.DaemonUri)
    ? "http://127.0.0.1:10090"
    : localAdminConfig.DaemonUri;

// 仍在使用默认密钥或密钥为空时只输出醒目的安全警告，不阻止启动。
var secretProblems = SharedSecretPolicy.DescribeWeakSecrets(
    checkAuthToken: false,
    authToken: null,
    checkDaemonToken: true,
    daemonToken: localAdminConfig.DaemonToken);
SharedSecretPolicy.WriteStartupWarning(secretProblems);

if (!DaemonHostGuard.ListenUriIsLoopback(listenUri))
{
    Console.ForegroundColor = ConsoleColor.Yellow;
    Console.WriteLine("【安全】守护进程监听地址不是回环地址：" + listenUri);
    Console.WriteLine("请确认防火墙只放行可信来源。Host 头必须与实际访问地址一致。");
    Console.ResetColor();
}

using var host = worker ? null : new ManagementHost(listenUri);
string key = host?.Key ?? Environment.GetEnvironmentVariable(ManagementHost.Secret)!;
builder.WebHost.UseUrls(worker ? "http://127.0.0.1:0" : listenUri);
if (worker)
{
    builder.Services.AddSingleton(sp => new DaemonLocalAdminProvider(
        new HttpClient(new SocketsHttpHandler { UseProxy = false }),
        Options.Create(new LocalAdminOptions { DaemonUri = hostUrl!, DaemonToken = key, AutoStartDaemon = false, Enabled = localAdminConfig.Enabled }),
        sp.GetRequiredService<ILogger<DaemonLocalAdminProvider>>()));
    builder.Services.AddSingleton<ILocalAdminProvider>(sp => sp.GetRequiredService<DaemonLocalAdminProvider>());
}
else
{
    // 注册 LocalAdmin 管理器与内嵌提供方
    builder.Services.AddSingleton<LocalAdminManager>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<LocalAdminManager>());
    builder.Services.AddSingleton<ServerUpdateService>();
    builder.Services.AddHostedService(sp => sp.GetRequiredService<ServerUpdateService>());
    builder.Services.AddSingleton<ILocalAdminProvider, EmbeddedLocalAdminProvider>();
}
var app = builder.Build();

// Daemon 自身退出是高危操作：会连带停止所有由它托管的游戏服。
if (!worker) DaemonExitHandler.Initialize(app.Services.GetRequiredService<IHostApplicationLifetime>());

// 守护进程认证：Host 必须对应当前连接。配置了 DaemonToken 时所有接口都要校验 Token；
// DaemonToken 为空时与旧版本一致不校验 Token（机器人此时也不会发送该请求头），启动时已输出安全警告。
app.Use(async (context, next) =>
{
    var options = context.RequestServices.GetRequiredService<IOptions<LocalAdminOptions>>().Value;
    string configuredHost = DaemonHostGuard.ConfiguredHost(options.DaemonUri);
    if (!DaemonHostGuard.IsAllowed(context.Connection.LocalIpAddress, context.Request.Headers.Host.ToString(), configuredHost))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new { error = "拒绝访问：Host 与监听地址不匹配" });
        return;
    }

    bool internalRequest = SharedSecretPolicy.FixedTimeEquals(key, context.Request.Headers["X-Daemon-Token"].ToString());
    if (!worker && internalRequest)
    {
        await next();
        return;
    }
    if (worker ? !internalRequest : !SharedSecretPolicy.IsEmpty(options.DaemonToken) &&
        (!context.Request.Headers.TryGetValue("X-Daemon-Token", out var token) ||
         !SharedSecretPolicy.FixedTimeEquals(token.ToString(), options.DaemonToken)))
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        await context.Response.WriteAsJsonAsync(new { error = "未授权：Daemon Token 不匹配" });
        return;
    }

    if (host != null && context.Request.Path.StartsWithSegments("/api/daemon") && !context.Request.Path.StartsWithSegments("/api/daemon/system")
        && context.Request.Path != "/api/daemon/shutdown")
        await host.ForwardAsync(context);
    else await next();
});

// Daemon API 路由
var api = app.MapGroup("/api/daemon");

if (host != null)
{
    api.MapGet("/ping", (LocalAdminManager manager) =>
    {
        int running = manager.Instances.Count(i => i.Running);
        return Results.Json(new DaemonPingResult("ok", ReleasePackages.Version, Environment.ProcessId, manager.Instances.Count, running));
    });
}
else
{
    api.MapGet("/ping", async (DaemonLocalAdminProvider provider, CancellationToken ct) =>
    {
        var ping = await provider.PingAsync(ct);
        return ping == null ? Results.StatusCode(503) : Results.Json(ping with { Version = ReleasePackages.Version, Pid = Environment.ProcessId });
    });
}
api.MapGet("/status", async (ILocalAdminProvider provider, IOptions<LocalAdminOptions> options, CancellationToken ct) =>
{
    var proc = Process.GetCurrentProcess();
    proc.Refresh();
    double wsMb = Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 1);
    double privMb = Math.Round(proc.PrivateMemorySize64 / (1024.0 * 1024.0), 1);
    double uptime = Math.Round((DateTime.UtcNow - proc.StartTime.ToUniversalTime()).TotalSeconds, 0);
    var ping = provider is DaemonLocalAdminProvider remote ? await remote.PingAsync(ct) : null;
    return Results.Json(new DaemonStatusResult(
        Online: true,
        Status: "running",
        Version: ReleasePackages.Version,
        Pid: Environment.ProcessId,
        StartTime: proc.StartTime,
        UptimeSeconds: uptime,
        MemoryWorkingSetMb: wsMb,
        MemoryPrivateMb: privMb,
        ThreadCount: proc.Threads.Count,
        ServerCount: ping?.ServerCount ?? 0,
        RunningServerCount: ping?.RunningCount ?? 0,
        ListenUri: options.Value.DaemonUri,
        Message: "守护进程正常运行中", HostPid: ping?.Pid));
});

api.MapGet("/servers", async (ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.ListServersAsync(ct);
    return Results.Json(res);
});

api.MapGet("/servers/{id}", async (string id, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var status = await provider.GetStatusAsync(id, ct);
    return status is not null ? Results.Json(status) : Results.NotFound(new { error = $"服务器不存在：{id}" });
});

api.MapGet("/servers/{id}/archive", async (string id, string? file, long? offset, ILocalAdminProvider provider, CancellationToken ct) =>
{
    try { var archive = await provider.ReadArchiveAsync(id, file, offset ?? 0, ct); return archive is null ? Results.NotFound() : Results.Json(archive); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
api.MapGet("/servers/{id}/poll", async (string id, long? after, int? limit, bool? waitForLines, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var poll = await provider.PollAsync(id, after, limit, ct, waitForLines == true);
    return poll is not null ? Results.Json(poll) : Results.NotFound(new { error = $"服务器不存在：{id}" });
});

api.MapPost("/servers", async (LocalServerSaveRequest req, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.CreateServerAsync(req, ct);
    return Results.Json(res, statusCode: res.Success ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest);
});

api.MapPut("/servers/{id}", async (string id, LocalServerSaveRequest req, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.UpdateServerAsync(id, req, ct);
    return Results.Json(res, statusCode: res.Success ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest);
});

api.MapDelete("/servers/{id}", async (string id, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.DeleteServerAsync(id, ct);
    return Results.Json(new { success = res.Success, response = res.Message, error = res.Error },
        statusCode: res.Success ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest);
});

api.MapPost("/servers/{id}/start", async (string id, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.StartAsync(id, ct);
    return Results.Json(new { success = res.Success, response = res.Message, error = res.Error });
});

api.MapPost("/servers/{id}/stop", async (string id, LocalStopRequest? req, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.StopAsync(id, req?.Force ?? false, ct);
    return Results.Json(new { success = res.Success, response = res.Message, error = res.Error });
});

api.MapPost("/servers/{id}/restart", async (string id, LocalRestartRequest? req, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.RestartAsync(id, req?.Force ?? false, ct);
    return Results.Json(new { success = res.Success, response = res.Message, error = res.Error });
});

api.MapPost("/servers/{id}/console", async (string id, LocalConsoleRequest req, ILocalAdminProvider provider, CancellationToken ct) =>
{
    string command = (req.Command ?? string.Empty).Trim();
    if (command.Length == 0)
        return Results.Json(new { error = "命令不能为空" }, statusCode: StatusCodes.Status400BadRequest);

    var res = await provider.SendConsoleAsync(id, command, ct);
    return Results.Json(new { success = res.Success, response = res.Message, error = res.Error });
});

api.MapPost("/servers/{id}/console/clear", async (string id, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.ClearConsoleAsync(id, ct);
    return Results.Json(new { success = res.Success, response = res.Message, error = res.Error });
});

api.MapPost("/servers/{id}/heartbeat", async (string id, LocalHeartbeatRequest req, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.SetHeartbeatAsync(id, req.Enabled ?? true, ct);
    return Results.Json(new { success = res.Success, response = res.Message, error = res.Error });
});

api.MapPost("/servers/{id}/console-level", async (string id, LocalConsoleLevelRequest req, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.SetConsoleLevelAsync(id, req.Level, ct);
    return Results.Json(res);
});

api.MapPost("/servers/{id}/cancel-restart", async (string id, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.CancelRestartAsync(id, ct);
    return Results.Json(new { success = res.Success, response = res.Message, error = res.Error });
});

api.MapPost("/servers/{id}/update", async (string id, string? by, LocalUpdateRequest? req, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.StartUpdateAsync(id, req ?? new LocalUpdateRequest(), by, ct);
    return Results.Json(res);
});

api.MapPost("/servers/{id}/update/{action}", async (string id, string action, string? by, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.ControlUpdateAsync(id, action, by, ct);
    return Results.Json(res);
});

api.MapGet("/servers/{id}/update", async (string id, string? checkBranch, ILocalAdminProvider provider, CancellationToken ct) =>
{
    var status = await provider.GetUpdateStatusAsync(id, ct, checkBranch);
    return status is not null ? Results.Json(status) : Results.NotFound(new { error = $"服务器不存在：{id}" });
});

api.MapGet("/update-batch", async (ILocalAdminProvider provider, CancellationToken ct) =>
    Results.Json(await provider.GetUpdateBatchAsync(ct)));
api.MapPost("/update-batch", async (LocalUpdateBatchRequest request, string? by, ILocalAdminProvider provider, CancellationToken ct) =>
    Results.Json(await provider.StartUpdateBatchAsync(request, by, ct)));
api.MapPost("/update-batch/{id:guid}/cancel", async (Guid id, ILocalAdminProvider provider, CancellationToken ct) =>
    Results.Json(await provider.CancelUpdateBatchAsync(id, ct)));

api.MapGet("/update-schedules", async (ILocalAdminProvider provider, CancellationToken ct) =>
    Results.Json(await provider.GetUpdateSchedulesAsync(ct)));
api.MapPost("/update-schedules", async (LocalUpdateScheduleRequest request, string? by, ILocalAdminProvider provider, CancellationToken ct) =>
    Results.Json(await provider.AddUpdateScheduleAsync(request, by, ct)));
api.MapDelete("/update-schedules/{id:guid}", async (Guid id, ILocalAdminProvider provider, CancellationToken ct) =>
    Results.Json(await provider.RemoveUpdateScheduleAsync(id, ct)));

api.MapGet("/config", async (ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.GetConfigAsync(ct);
    return Results.Json(res);
});

api.MapPost("/config/resave", async (ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.ResaveConfigAsync(ct);
    return Results.Json(new { success = res.Success, response = res.Message, error = res.Error });
});

api.MapGet("/executables", async (ILocalAdminProvider provider, CancellationToken ct) =>
{
    var res = await provider.FindExecutablesAsync(ct);
    return Results.Json(res);
});

api.MapPost("/shutdown", (IHostApplicationLifetime lifetime) =>
{
    Task.Run(async () =>
    {
        await Task.Delay(500);
        lifetime.StopApplication();
    });
    return Results.Json(new { success = true, response = "守护进程正在关闭..." });
});

if (worker)
{
    using var parent = Process.GetProcessById(int.Parse(Environment.GetEnvironmentVariable("QCHA_PARENT_PID")!));
    _ = parent.WaitForExitAsync().ContinueWith(_ => app.Lifetime.StopApplication());
    await app.StartAsync();
    string ready = Environment.GetEnvironmentVariable(ManagementHost.Ready)!;
    File.WriteAllText(ready + ".tmp", app.Urls.Single());
    File.Move(ready + ".tmp", ready);
    await app.WaitForShutdownAsync();
    return;
}

api.MapGet("/system", (ServerUpdateService updates) => Results.Json(host!.Inventory(updates)));
api.MapPost("/system/install", (ComponentInstall request, ServerUpdateService updates) =>
{
    if (request.Component is not ("daemon" or "plugin") || !ReleasePackages.Valid(request.Tag))
        return Results.BadRequest();
    return host!.Install(request, updates, app.Lifetime.ApplicationStopping) ? Results.Ok() : Results.Conflict();
});
api.MapPost("/system/finish/{id:guid}", async (Guid id, bool commit) =>
    await host!.FinishAsync(id, commit) ? Results.Ok() : Results.Conflict());
api.MapPost("/system/restart", async (CancellationToken ct) =>
{
    try
    {
        await host!.SwitchAsync(null, null, ct);
        return Results.Json(new { success = true, response = "管理进程已热重启，游戏进程保持运行" });
    }
    catch (Exception e) { return Results.Json(new { success = false, error = e.Message }); }
});

Console.ForegroundColor = ConsoleColor.Cyan;
Console.WriteLine("================================================================================");
Console.WriteLine("  Qcha LocalAdmin 独立守护进程 (Server_Qcha.Daemon)");
Console.WriteLine($"  进程 PID: {Environment.ProcessId}");
Console.WriteLine($"  监听地址: {listenUri}");
Console.WriteLine("  提示：本守护进程负责托管 SCPSL 游戏服并维持控制台长连接。");
Console.WriteLine("  当关闭或重启 Server_Qcha.Bot 面板时，游戏服不受任何影响，玩家不会断开！");
Console.WriteLine("================================================================================");
Console.ResetColor();

await app.StartAsync();
string? active = ReleasePackages.Active("Daemon");
if (active != null && !ReleasePackages.IsNewerFolder(active)) active = null;
try { await host!.SwitchAsync(active, null, default); }
catch when (active != null) { await host!.SwitchAsync(null, null, default); }
_ = host!.MonitorAsync(app.Lifetime.ApplicationStopping);
await app.WaitForShutdownAsync();
