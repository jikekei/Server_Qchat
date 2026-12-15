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
        bool Newer(string? current) => current != null && latest != null &&
            ReleasePackages.Order(latest.Version) > ReleasePackages.Order(current);
        var plugins = inventory?.Plugins.Select(p =>
        {
            string? target = latest?.Plugin(p.Beta).Version;
            return new { p.Id, p.Name, p.Beta, p.Current, p.State, p.Detail, p.Error, target,
                available = target != null && p.Current != null && Version.Parse(target) > Version.Parse(p.Current) };
        }).ToArray();
        return new
        {
            beta = _beta, checkedAt = _checked, error = _error, tag = latest?.Tag,
            current = ReleasePackages.Version, webAvailable = Newer(ReleasePackages.Version),
            daemon = inventory?.Worker, daemonAvailable = Newer(inventory?.Worker),
            embedded = remote == null, connected = inventory != null, plugins,
            busy = _busy != 0 || inventory?.Busy == true, message = _message,
            hostMessage = inventory?.Message
        };
    }

    public async Task InstallAsync(ComponentInstall request, CancellationToken ct)
    {
        var latest = Latest;
        if (latest == null || latest.Tag != request.Tag) throw new InvalidOperationException("版本已变化，请重新检查");
        if (request.Component is "plugin" or "daemon" && provider is DaemonLocalAdminProvider remote)
        {
            await remote.InstallComponentAsync(request, ct);
            return;
        }
        if (request.Component == "web")
        {
            if (provider is not DaemonLocalAdminProvider)
                throw new InvalidOperationException("内嵌模式与游戏共用进程，请在维护窗口升级面板");
            if (ReleasePackages.Order(latest.Version) <= ReleasePackages.Order(ReleasePackages.Version))
                throw new InvalidOperationException("无需升级");
        }
        else if (request.Component != "plugin") throw new InvalidOperationException("组件不可用");
        if (Interlocked.Exchange(ref _busy, 1) != 0) throw new InvalidOperationException("正在更新");
        _message = "正在下载发布包…";
        _ = Task.Run(async () =>
        {
            try
            {
                if (request.Component == "plugin")
                {
                    await services.GetRequiredService<ServerUpdateService>().InstallPluginsAsync(
                        latest, request.ServerIds ?? [], lifetime.ApplicationStopping);
                    _message = "插件任务已提交";
                    return;
                }
                var folder = await ReleasePackages.ExtractAsync(latest.Package!, lifetime.ApplicationStopping);
                _message = "面板正在切换版本，请稍后刷新并重新登录";
                await Task.Delay(1800, lifetime.ApplicationStopping);
                PanelUpgrade.Schedule(folder, latest.Version, lifetime);
            }
            catch (Exception ex)
            {
                log.LogError(ex, "系统更新失败");
                _message = "更新失败：" + ex.Message;
            }
            finally { Interlocked.Exchange(ref _busy, 0); }
        });
    }
}
