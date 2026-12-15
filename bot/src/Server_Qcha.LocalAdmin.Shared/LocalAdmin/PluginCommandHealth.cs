using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Qchat.GameAdmin;
using Qchat.Security;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Server.Qcat.LocalAdmin;

internal enum PluginCommandHealth { Healthy, Unverified, PluginFailed }

public sealed partial class ServerUpdateService
{
    private static Task<PluginCommandHealth> VerifyPluginCommandAsync(
        LocalServerInstance instance, string labRoot, long after, CancellationToken ct)
    {
        string config = Path.Combine(labRoot, "configs", instance.Definition.GamePort.ToString(), "Server_Qcha", "config.yml");
        return ProbePluginAsync(
            () => instance.ReadLines(after, int.MaxValue, out _, out _, out _)
                .Where(line => line.Kind is ConsoleLineKind.Output or ConsoleLineKind.Stdout or ConsoleLineKind.Stderr).Select(line => line.Text),
            () => instance.Running, config, TimeSpan.FromSeconds(1), 8, ct);
    }

    internal static async Task<PluginCommandHealth> ProbePluginAsync(Func<IEnumerable<string>> logs, Func<bool> running,
        string config, TimeSpan retryDelay, int attempts, CancellationToken ct)
    {
        for (int i = 0; i < attempts; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (!running()) return PluginCommandHealth.Unverified;

            IPEndPoint? endpoint = null;
            bool pluginFailed = false;
            foreach (string line in logs())
            {
                if (TryGetPluginEndpoint(line, out var address))
                {
                    endpoint = address;
                    pluginFailed = false;
                }
                else if (IsExplicitPluginFailure(line))
                {
                    endpoint = null;
                    pluginFailed = true;
                }
            }

            if (pluginFailed) return PluginCommandHealth.PluginFailed;
            if (endpoint != null && await QueryPluginAsync(endpoint, config, ct) && running())
                return PluginCommandHealth.Healthy;

            if (i + 1 < attempts)
                await Task.Delay(retryDelay, ct);
        }

        return PluginCommandHealth.Unverified;
    }

    private static bool IsExplicitPluginFailure(string line)
    {
        if (line.Contains("[Server_Qcha] 端口探测失败：", StringComparison.Ordinal) &&
            line.Contains("TCP 服务未启动", StringComparison.Ordinal)) return true;
        if (line.Contains("[LOADER] Couldn't enable the plugin 'Server_Qcha',", StringComparison.Ordinal)) return true;
        const string marker = "[LOADER] Couldn't load the plugin inside '";
        int start = line.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0) return false;
        start += marker.Length;
        int end = line.IndexOf('\'', start);
        if (end < 0) return false;
        string path = line[start..end].Replace('\\', '/');
        return string.Equals(path[(path.LastIndexOf('/') + 1)..], "Server_Qcha.dll", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool TryGetPluginEndpoint(string line, out IPEndPoint? endpoint)
    {
        endpoint = null;
        const string prefix = "[Server_Qcha] TCP 命令服务已启动 → ";
        int start = line.IndexOf(prefix, StringComparison.Ordinal);
        if (start < 0) return false;
        start += prefix.Length;
        int end = line.IndexOf(" (从 BasePort ", start, StringComparison.Ordinal);
        if (end < 0) return false;
        string value = line[start..end];
        int colon = value.LastIndexOf(':'); // Plugin logs IPv6 without square brackets.
        if (colon < 1 || !IPAddress.TryParse(value[..colon], out var address) ||
            !int.TryParse(value[(colon + 1)..], out int port) || port is < 1 or > 65535)
            return false;

        if (address.Equals(IPAddress.Any)) address = IPAddress.Loopback;
        else if (address.Equals(IPAddress.IPv6Any)) address = IPAddress.IPv6Loopback;
        else if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();

        endpoint = new IPEndPoint(address, port);
        return true;
    }

    private static async Task<bool> QueryPluginAsync(IPEndPoint endpoint, string config, CancellationToken ct)
    {
        try
        {
            // Only contact the local listener announced by this instance, never ConnectHost/BotIP.
            if (!IPAddress.IsLoopback(endpoint.Address) && !NetworkInterface.GetAllNetworkInterfaces()
                .SelectMany(nic => nic.GetIPProperties().UnicastAddresses).Any(ip => ip.Address.Equals(endpoint.Address)))
                return false;

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(2));
            var yaml = new YamlStream();
            using (var reader = File.OpenText(config)) yaml.Load(reader);
            if (yaml.Documents.Count != 1 || yaml.Documents[0].RootNode is not YamlMappingNode settings)
                return false;
            settings.Children.TryGetValue(new YamlScalarNode("auth_token"), out var tokenNode);
            if (tokenNode != null && tokenNode is not YamlScalarNode) return false;
            var scalar = tokenNode as YamlScalarNode;
            string token = scalar?.Value ?? "";
            if (scalar?.Style == ScalarStyle.Plain && (token == "~" ||
                string.Equals(token, "null", StringComparison.OrdinalIgnoreCase))) token = "";
            if (!TcpAuthEnvelope.TrySeal(token, "game-admin-capabilities", out var wire, out _)) return false;

            using var client = new TcpClient(endpoint.AddressFamily);
            await client.ConnectAsync(endpoint, timeout.Token);
            using var stream = client.GetStream();
            await AdminFrame.Write(stream, wire, timeout.Token, AdminFrame.MaxRequestLength);
            byte[] magic = new byte[4];
            await AdminFrame.ReadExactly(stream, magic, 0, magic.Length, timeout.Token);
            return magic.SequenceEqual(AdminFrame.Magic) &&
                await AdminFrame.ReadBody(stream, timeout.Token, 64) == "QGA1";
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return false; }
        catch (Exception ex) when (ex is IOException or SocketException or UnauthorizedAccessException
            or InvalidDataException or YamlException or NetworkInformationException or ArgumentException) { return false; }
    }
}
