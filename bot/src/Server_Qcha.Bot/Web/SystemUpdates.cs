using Server.Qcat.LocalAdmin;

namespace Server.Qcat.Web;

internal sealed class SystemUpdates(ILocalAdminProvider provider, IHostApplicationLifetime lifetime,
    ILogger<SystemUpdates> log, IServiceProvider services) : BackgroundService
{
    private volatile ProductRelease[] _releases = [];
    private readonly SemaphoreSlim _check = new(1);
    private DateTimeOffset? _checked;
    private string? _error;
    private volatile string? _message = File.Exists(PanelUpgrade.ErrorPath) ? File.ReadAllText(PanelUpgrade.ErrorPath) : null;
    private int _busy;
    private static string ChannelFile => Path.Combine(ReleasePackages.Root, "channel");
    private bool _beta = File.Exists(ChannelFile) ? File.ReadAllText(ChannelFile) == "beta" :
        ReleasePackages.Version.Contains("-beta.");
    private ProductRelease? Latest => _releases.FirstOrDefault(r => (_beta || !r.Prerelease) && r.Package != null);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(6));
        do { await CheckAsync(null, stoppingToken); }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task CheckAsync(bool? beta, CancellationToken ct)
    {
        await _check.WaitAsync(ct);
        try
        {
            if (beta.HasValue)
            {
                Directory.CreateDirectory(ReleasePackages.Root);
                File.WriteAllText(ChannelFile, beta.Value ? "beta" : "stable");
                _beta = beta.Value;
            }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            _releases = await ReleasePackages.ListAsync(timeout.Token);
            _error = null;
            _checked = DateTimeOffset.Now;
        }
        catch (Exception ex) { _error = "GitHub 检查失败：" + ex.Message; }
        finally { _check.Release(); }
    }

    public async Task<object> StatusAsync(CancellationToken ct)
    {
        var remote = provider as DaemonLocalAdminProvider;
        var inventory = remote == null
            ? new SystemInventory(services.GetRequiredService<ServerUpdateService>().Plugins(), null, null, false)
            : await remote.InventoryAsync(ct);
        var latest = Latest;
        bool rollback = latest?.Rollback(ReleasePackages.Version) == true || latest?.Rollback(inventory?.Worker) == true ||
            latest?.Rollback(inventory?.Host) == true;
        bool hostRequired = remote != null && latest != null && latest.RequiresHost(inventory?.Host);
        bool webAvailable = latest?.Changes(ReleasePackages.Version) == true;
        bool daemonAvailable = latest?.Changes(inventory?.Worker) == true;
        var plugins = inventory?.Plugins.Select(p =>
        {
            string? target = latest?.Plugin(p.Beta).Version;
            return new { p.Id, p.Name, p.Global, p.Beta, p.Current, p.State, p.Detail, p.Error, target,
                available = target != null && p.Current != null && Version.Parse(target) > Version.Parse(p.Current) };
        }).ToArray();
        return new
        {
            beta = _beta, checkedAt = _checked, error = _error, tag = latest?.Tag,
            current = ReleasePackages.Version, webAvailable, rollback, hostRequired, host = inventory?.Host,
            manual = remote == null || inventory?.Worker == null || latest?.RequiresManualInstall(inventory.Host, PanelUpgrade.OriginalVersion) == true,
            packageUrl = latest?.Package?.Url,
            daemon = inventory?.Worker, daemonAvailable,
            embedded = remote == null, connected = inventory != null, plugins,
            busy = _busy != 0 || inventory?.Busy == true, message = _message,
            hostMessage = inventory?.Message
        };
    }

    public async Task InstallAsync(ComponentInstall request, CancellationToken ct)
    {
        var latest = Latest;
        if (latest == null || latest.Tag != request.Tag) throw new InvalidOperationException("版本已变化，请重新检查");
        if (request.Component == "plugin" && provider is DaemonLocalAdminProvider remote)
        {
            await remote.InstallComponentAsync(request, ct);
            return;
        }
        bool web = latest.Changes(ReleasePackages.Version);
        bool daemon = false;
        if (request.Component == "system")
        {
            if (provider is not DaemonLocalAdminProvider admin)
                throw new InvalidOperationException("内嵌模式请在维护窗口升级面板");
            var inventory = await admin.InventoryAsync(ct);
            if (inventory?.Worker == null || latest.RequiresManualInstall(inventory.Host, PanelUpgrade.OriginalVersion))
                throw new InvalidOperationException("请在维护窗口手动替换完整发布包");
            daemon = latest.Changes(inventory.Worker);
            if (!web && !daemon) throw new InvalidOperationException("无需升级");
            if (inventory.Busy) throw new InvalidOperationException("守护端正在更新");
        }
        else if (request.Component != "plugin") throw new InvalidOperationException("组件不可用");
        if (Interlocked.Exchange(ref _busy, 1) != 0) throw new InvalidOperationException("正在更新");
        _message = "正在下载发布包…";
        _ = Task.Run(async () =>
        {
            PanelUpgrade.Handoff? handoff = null;
            try
            {
                if (request.Component == "plugin")
                {
                    await services.GetRequiredService<ServerUpdateService>().InstallPluginsAsync(
                        latest, request.ServerIds ?? [], lifetime.ApplicationStopping);
                    _message = "插件任务已处理，共享插件替换后需启动验证";
                    return;
                }
                var token = lifetime.ApplicationStopping;
                var folder = web ? await ReleasePackages.ExtractAsync(latest.Package!, token) : null;
                if (daemon)
                {
                    _message = "正在切换守护管理进程，验证通过后再更新面板";
                    var admin = (DaemonLocalAdminProvider)provider;
                    if (web)
                    {
                        var options = services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Server.Qcat.Configuration.LocalAdminOptions>>().Value;
                        handoff = new(Guid.NewGuid(), options.DaemonUri, options.DaemonToken);
                    }
                    await admin.InstallComponentAsync(request with { Component = "daemon", Transaction = handoff?.Id }, token);
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromMinutes(6));
                    SystemInventory? status;
                    do
                    {
                        await Task.Delay(1500, timeout.Token);
                        status = await admin.InventoryAsync(timeout.Token);
                    } while (status == null || status.Busy);
                    if (status.Worker != latest.Version)
                        throw new IOException(status.Message ?? "守护管理进程更新失败");
                    // 等待 Host 的 15 秒自动回退窗口结束。
                    await Task.Delay(16000, token);
                    if ((await admin.InventoryAsync(token))?.Worker != latest.Version)
                        throw new IOException("守护管理进程未保持目标版本，已停止更新面板");
                }
                if (folder == null) { _message = "守护管理进程已更新"; return; }
                _message = "面板正在切换版本，请稍后刷新并重新登录";
                await Task.Delay(1800, lifetime.ApplicationStopping);
                PanelUpgrade.Schedule(folder, latest.Version, lifetime, handoff);
            }
            catch (Exception ex)
            {
                if (handoff != null)
                {
                    try { await handoff.FinishAsync(false); }
                    catch (Exception rollback) { log.LogWarning(rollback, "未确认联动回退，请检查 Host 状态"); }
                }
                log.LogError(ex, "系统更新失败");
                _message = "更新失败：" + ex.Message;
            }
            finally { Interlocked.Exchange(ref _busy, 0); }
        });
    }
}
