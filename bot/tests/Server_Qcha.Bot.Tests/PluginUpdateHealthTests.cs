using System.Net;
using System.Net.Sockets;
using Server.Qcat.LocalAdmin;
using SocketServer;

namespace Server.Qcat.Tests;

public class PluginUpdateHealthTests
{
    [Theory]
    [InlineData("0.0.0.0", "127.0.0.1")]
    [InlineData("::", "::1")]
    [InlineData("127.0.0.1", "127.0.0.1")]
    public void ProbeUsesActualPortAndLocalBindAddress(string bind, string expected)
    {
        Assert.True(ServerUpdateService.TryGetPluginEndpoint(Ready(bind, 10123), out var endpoint));
        Assert.Equal(new IPEndPoint(IPAddress.Parse(expected), 10123), endpoint);
        Assert.False(ServerUpdateService.TryGetPluginEndpoint(Ready(bind, 65536), out _));
    }

    [Fact]
    public async Task AStartupLogIsNotAHealthyPlugin()
    {
        var result = await ServerUpdateService.ProbePluginAsync(() => [Ready("0.0.0.0", 10123)],
            () => true, Path.Combine(AppContext.BaseDirectory, Guid.NewGuid() + ".yml"), TimeSpan.Zero, 2, default);
        Assert.Equal(PluginCommandHealth.Unverified, result);
    }

    [Theory]
    [InlineData("[Server_Qcha] 端口探测失败：从 10087 到 10186 均被占用，TCP 服务未启动")]
    [InlineData("[LOADER] Couldn't enable the plugin 'Server_Qcha', Version: 2.4.0, Author: 'Fantasy Galaxy'")]
    [InlineData("[LOADER] Couldn't load the plugin inside '/plugins/7777/Server_Qcha.dll'")]
    public async Task ExplicitPluginFailureIsDifferentFromAMissingLog(string failure)
    {
        Assert.Equal(PluginCommandHealth.PluginFailed, await ServerUpdateService.ProbePluginAsync(
            () => [failure], () => true, "", TimeSpan.Zero, 1, default));
        Assert.Equal(PluginCommandHealth.Unverified, await ServerUpdateService.ProbePluginAsync(
            () => [], () => true, "", TimeSpan.Zero, 1, default));
    }

    [Theory]
    [InlineData("test token # with colon: abc", "QGA1", true)]
    [InlineData("wrong token", "QGA1", false)]
    [InlineData("test token # with colon: abc", "unknown command", false)]
    public async Task ChecksReadOnlyCommandAgainstActualListener(string configuredToken, string reply, bool healthy)
    {
        using var reserve = new TcpListener(IPAddress.Loopback, 0);
        reserve.Start();
        int port = ((IPEndPoint)reserve.LocalEndpoint).Port;
        reserve.Stop();
        string config = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid() + ".yml");
        const string token = "test token # with colon: abc";
        await File.WriteAllTextAsync(config, "auth_token: '" + configuredToken + "' # unrelated comment");
        int attempts = 0;
        string? command = null;
        var server = new TcpCommandServer("127.0.0.1", port, cmd => { command = cmd; return reply; }, () => token);
        try
        {
            server.Start();
            var outcome = await ServerUpdateService.ProbePluginAsync(
                () => ++attempts == 1 ? [] : [Ready("0.0.0.0", port)],
                () => true, config, TimeSpan.Zero, 3, default);
            Assert.Equal(healthy ? PluginCommandHealth.Healthy : PluginCommandHealth.Unverified, outcome);
            Assert.Equal(healthy ? 2 : 3, attempts);
            Assert.Equal(configuredToken == token ? "game-admin-capabilities" : null, command);
        }
        finally
        {
            server.Stop();
            File.Delete(config);
        }
    }

    [Fact]
    public async Task ProbeHonorsCancellation()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ServerUpdateService.ProbePluginAsync(
            () => [], () => true, "", TimeSpan.Zero, 1, cts.Token));
    }

    private static string Ready(string bind, int port) =>
        $"[INFO] [Server_Qcha] TCP 命令服务已启动 → {bind}:{port} (从 BasePort 10087 探测)";
}
