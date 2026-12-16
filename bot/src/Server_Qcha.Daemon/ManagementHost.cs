using System.Diagnostics;
using System.Net;
using Server.Qcat.LocalAdmin;
using Server.Qcat.LocalAdmin.Models;

// Host 持有游戏进程和控制台。管理进程通过独立的回环端口调用同一套 LocalAdmin 接口。
internal sealed class ManagementHost : IDisposable
{
    internal const string Parent = "QCHA_MANAGEMENT_HOST";
    internal const string Secret = "QCHA_MANAGEMENT_KEY";
    internal const string Ready = "QCHA_MANAGEMENT_READY";
    internal readonly string Key = Guid.NewGuid().ToString("N");
    private readonly HttpClient _client = new(new SocketsHttpHandler { UseProxy = false });
    private readonly SemaphoreSlim _gate = new(1);
    private readonly string _origin;
    private volatile Worker? _active;
    private sealed record Worker(Process Process, Uri Address, string Folder, string Version);
    public ManagementHost(string listen)
    {
        var endpoint = new Uri(listen);
        _origin = new UriBuilder(endpoint) { Host = endpoint.Host is "0.0.0.0" or "[::]" or "localhost" ? "127.0.0.1" : endpoint.Host }.Uri.AbsoluteUri;
        _client.DefaultRequestHeaders.Add("X-Daemon-Token", Key);
    }

    private int _installing;
    private sealed record Pending(Guid Id, Worker Previous, Worker Candidate);
    private volatile Pending? _pending;

    public async Task<bool> FinishAsync(Guid id, bool commit)
    {
        await _gate.WaitAsync();
        try
        {
            if (_pending is not { } pending || pending.Id != id) return false;
            bool accept = commit && !pending.Candidate.Process.HasExited;
            if (accept)
            {
                ReleasePackages.Activate("Daemon", pending.Candidate.Folder);
                Stop(pending.Previous.Process);
                _message = "联动更新成功";
            }
            else
            {
                _active = pending.Previous;
                Stop(pending.Candidate.Process);
                _message = "联动更新未完成，已恢复管理进程 " + pending.Previous.Version;
            }
            _pending = null;
            return accept == commit;
        }
        finally { _gate.Release(); }
    }

    private async Task ExpireAsync(Guid id)
    {
        await Task.Delay(TimeSpan.FromMinutes(3));
        await FinishAsync(id, false);
    }

    private volatile string? _message;
    public SystemInventory Inventory(ServerUpdateService updates) =>
        new(updates.Plugins(), _active?.Version, _message, Volatile.Read(ref _installing) != 0, ReleasePackages.Version);

    public bool Install(ComponentInstall request, ServerUpdateService updates, CancellationToken ct)
    {
        if (_pending != null || Interlocked.Exchange(ref _installing, 1) != 0) return false;
        _message = "正在获取 GitHub 发布包…";
        _ = Task.Run(async () =>
        {
            try
            {
                var release = await ReleasePackages.GetAsync(request.Tag, ct);
                if (request.Component == "daemon")
                {
                    if (release.RequiresHost(ReleasePackages.Version))
                        throw new InvalidOperationException("请在维护窗口更新 Host");
                    if (_active == null || !release.Changes(_active.Version))
                        throw new InvalidOperationException("无需更新守护进程");
                    var folder = await ReleasePackages.ExtractAsync(release.Package ?? throw new IOException("无匹配安装包"), ct);
                    if (!File.Exists(Path.Combine(folder, "runtime", "Server_Qcha.Daemon.dll")))
                        throw new IOException("缺少管理进程文件");
                    _message = "正在验证新版与 Host 的连接…";
                    await SwitchAsync(folder, release.Version, ct, request.Transaction);
                    _message = "守护进程已切换至 " + release.Version;
                }
                else
                {
                    await updates.InstallPluginsAsync(release, request.ServerIds ?? [], ct);
                    _message = "插件任务已处理，请查看各服状态，共享插件替换后需启动验证";
                }
            }
            catch (Exception ex) { _message = "更新失败：" + ex.Message; }
            finally { Interlocked.Exchange(ref _installing, 0); }
        });
        return true;
    }

    public async Task SwitchAsync(string? folder, string? expected, CancellationToken ct, Guid? transaction = null)
    {
        if (!await _gate.WaitAsync(0, ct)) throw new InvalidOperationException("守护进程正在切换");
        Process? candidate = null;
        var ready = Path.Combine(ReleasePackages.Root, Guid.NewGuid() + ".ready");
        try
        {
            if (_pending != null) throw new InvalidOperationException("等待面板确认联动更新");
            Directory.CreateDirectory(ReleasePackages.Root);
            folder ??= _active?.Folder ?? Path.GetDirectoryName(Environment.ProcessPath!)!;
            var exe = Path.Combine(folder, ReleasePackages.Exe("Daemon"));
            var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            if (!File.Exists(exe) && Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet" && expected is null)
            {
                info.FileName = Environment.ProcessPath!;
                info.ArgumentList.Add(typeof(ManagementHost).Assembly.Location);
            }
            info.Environment[Parent] = _origin;
            info.Environment[Secret] = Key;
            info.Environment[Ready] = ready;
            info.Environment["QCHA_PARENT_PID"] = Environment.ProcessId.ToString();
            candidate = Process.Start(info)!;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            while (!File.Exists(ready))
            {
                if (candidate.HasExited) throw new InvalidOperationException("新版守护进程启动失败");
                await Task.Delay(100, timeout.Token);
            }
            var uri = new Uri(File.ReadAllText(ready));
            var ping = await _client.GetFromJsonAsync<DaemonPingResult>(new Uri(uri, "/api/daemon/ping"), timeout.Token);
            if (ping?.Pid != candidate.Id || ping.Status != "ok" || expected != null && ping.Version != expected)
                throw new InvalidOperationException("新版守护进程未通过版本或 Host 连接检查");
            if (expected != null)
            {
                await Task.Delay(1500, timeout.Token);
                var status = await _client.GetFromJsonAsync<DaemonStatusResult>(new Uri(uri, "/api/daemon/status"), timeout.Token);
                if (status?.HostPid != Environment.ProcessId || candidate.HasExited)
                    throw new InvalidOperationException("新版管理进程无法读取当前 Host 状态");
            }
            var old = _active;
            if (expected != null && transaction == null) ReleasePackages.Activate("Daemon", folder);
            _active = new(candidate, uri, folder, ping.Version);
            candidate = null;
            if (old != null && transaction is Guid id)
            {
                _pending = new(id, old, _active);
                _ = ExpireAsync(id);
            }
            else if (old != null) _ = RetireAsync(old);
        }
        finally
        {
            _gate.Release();
            Stop(candidate);
            File.Delete(ready);
        }
    }

    private async Task RetireAsync(Worker old)
    {
        // 已转发的控制台长轮询仍可完成。新进程早退时直接交还原进程。
        var current = _active!;
        await Task.WhenAny(current.Process.WaitForExitAsync(), Task.Delay(15000));
        await _gate.WaitAsync();
        try
        {
            if (_active == current && current.Process.HasExited && !old.Process.HasExited)
            {
                _active = old;
                ReleasePackages.Activate("Daemon", old.Folder);
                _message = "新版管理进程提前退出，已恢复 " + old.Version;
                current.Process.Dispose();
            }
            else Stop(old.Process);
        }
        finally { _gate.Release(); }
    }

    public async Task ForwardAsync(HttpContext ctx)
    {
        var worker = _active;
        if (worker is null || worker.Process.HasExited)
        {
            ctx.Response.StatusCode = 503;
            return;
        }
        var req = ctx.Request;
        using var msg = new HttpRequestMessage(new HttpMethod(req.Method),
            new Uri(worker.Address.GetLeftPart(UriPartial.Authority) + req.Path.ToUriComponent() + req.QueryString));
        if (req.ContentLength > 0 || req.Headers.ContainsKey("Transfer-Encoding"))
        {
            msg.Content = new StreamContent(req.Body);
            msg.Content.Headers.TryAddWithoutValidation("Content-Type", req.ContentType);
        }
        using var result = await _client.SendAsync(msg, ctx.RequestAborted);
        ctx.Response.StatusCode = (int)result.StatusCode;
        ctx.Response.ContentType = result.Content.Headers.ContentType?.ToString();
        await result.Content.CopyToAsync(ctx.Response.Body, ctx.RequestAborted);
    }

    public async Task MonitorAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await Task.Delay(2000, ct);
            if (_active is not { } worker || !worker.Process.HasExited) continue;
            if (_pending is { } pending)
            {
                await FinishAsync(pending.Id, false);
                continue;
            }
            try { await SwitchAsync(worker.Folder, null, ct); }
            catch (Exception ex) { Console.Error.WriteLine(ex.Message); }
        }
    }

    private static void Stop(Process? p)
    {
        if (p == null) return;
        try { if (!p.HasExited) p.Kill(); }
        catch (InvalidOperationException) { }
        finally { p.Dispose(); }
    }

    public void Dispose()
    {
        Stop(_pending?.Previous.Process);
        Stop(_active?.Process);
        _client.Dispose();
    }
}
