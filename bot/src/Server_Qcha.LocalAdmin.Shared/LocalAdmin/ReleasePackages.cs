using System.IO.Compression;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Server.Qcat.LocalAdmin;

public sealed record ReleaseAsset(string Name, [property: JsonPropertyName("browser_download_url")] string Url, string? Label = null);
public sealed record ProductRelease([property: JsonPropertyName("tag_name")] string Tag, bool Draft,
    bool Prerelease, ReleaseAsset[] Assets)
{
    public string Version => Tag.TrimStart('v');
    public bool Rollback(string? current) => current?.Contains("-beta.") == true && !Prerelease &&
        !Version.Contains("-beta.") && ReleasePackages.Order(Version) < ReleasePackages.Order(current);

    public bool Changes(string? current) => current != null &&
        (Rollback(current) || ReleasePackages.Order(Version) > ReleasePackages.Order(current));

    public bool RequiresManualInstall(string? host, string basePanel) =>
        RequiresHost(host) || ReleasePackages.Order(Version) < ReleasePackages.Order(basePanel);

    public bool RequiresHost(string? host)
    {
        if (host == Version) return false;
        if (host == null || ReleasePackages.Order(host) > ReleasePackages.Order(Version)) return true;
        if (Package is not { Label: { } label } package) return true;
        var prefix = package.Name + " (Host >= ";
        if (!label.StartsWith(prefix, StringComparison.Ordinal) || !label.EndsWith(')')) return true;
        var minimum = label[prefix.Length..^1];
        return !ReleasePackages.Valid(minimum) || ReleasePackages.Order(host) < ReleasePackages.Order(minimum);
    }

    public ReleaseAsset? Package => Assets.FirstOrDefault(a => a.Name ==
        $"Server_Qcha.Bot-{Tag}-{(OperatingSystem.IsWindows() ? "win" : "linux")}-x64.zip");

    public (ReleaseAsset? Asset, string? Version) Plugin(bool beta)
    {
        foreach (var a in Assets)
        {
            if (beta && a.Name == "Server_Qcha-LabAPI-scpsl-15-public-beta-27216658.zip") return (a, "2.4.0");
            var match = Regex.Match(a.Name, beta
                ? @"^Server_Qcha-LabAPI-scpsl-15-public-beta-v(\d+\.\d+\.\d+)\.zip$"
                : @"^Server_Qcha-LabAPI-v(\d+\.\d+\.\d+)\.zip$");
            if (match.Success) return (a, match.Groups[1].Value);
        }
        return (null, null);
    }
}

public static class ReleasePackages
{
    public static string Version => Assembly.GetEntryAssembly()!.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
        .InformationalVersion.Split('+')[0];
    public static string Root => Path.Combine(Directory.GetCurrentDirectory(), "data", "system-updates");
    public static string Exe(string component) => $"Server_Qcha.{component}" + (OperatingSystem.IsWindows() ? ".exe" : "");
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(4),
        DefaultRequestHeaders = { { "User-Agent", "Server-Qcha-Updater" } } };
    private const string Api = "https://api.github.com/repos/jikekei/Server_Qchat/releases";
    public static async Task<ProductRelease[]> ListAsync(CancellationToken ct)
    {
        var releases = await Client.GetFromJsonAsync<ProductRelease[]>(Api + "?per_page=50", ct);
        return releases!.Where(r => !r.Draft && Valid(r.Tag)).OrderByDescending(r => Order(r.Tag)).ToArray();
    }

    public static bool Valid(string tag) => Regex.IsMatch(tag, @"^v\d+\.\d+\.\d+(-beta\.\d+)?$");
    public static Version Order(string version)
    {
        var parts = version.TrimStart('v').Split("-beta.");
        var v = System.Version.Parse(parts[0]);
        return new(v.Major, v.Minor, v.Build, parts.Length == 1 ? int.MaxValue : int.Parse(parts[1]));
    }

    public static async Task<ProductRelease> GetAsync(string tag, CancellationToken ct)
    {
        if (!Valid(tag)) throw new InvalidOperationException("版本号无效");
        return await Client.GetFromJsonAsync<ProductRelease>(Api + "/tags/" + tag, ct)
            ?? throw new InvalidOperationException("GitHub 未返回版本");
    }

    private static readonly SemaphoreSlim Download = new(1);
    public static async Task<string> ExtractAsync(ReleaseAsset asset, CancellationToken ct)
    {
        if (!asset.Url.StartsWith("https://github.com/jikekei/Server_Qchat/releases/download/", StringComparison.Ordinal)
            || Path.GetFileName(asset.Name) != asset.Name) throw new InvalidDataException("发布包来源不符");
        string target = Path.Combine(Root, asset.Name[..^4]);
        await Download.WaitAsync(ct);
        try
        {
            if (Directory.Exists(target)) return target;
            Directory.CreateDirectory(Root);
            string temp = target + "." + Guid.NewGuid().ToString("N");
            try
            {
                await using (var file = File.Create(temp + ".zip"))
                await using (var stream = await Client.GetStreamAsync(asset.Url, ct))
                    await stream.CopyToAsync(file, ct);
                ZipFile.ExtractToDirectory(temp + ".zip", temp);
                if (!OperatingSystem.IsWindows())
                    foreach (string app in new[] { "Bot", "Daemon" })
                    {
                        string exe = Path.Combine(temp, Exe(app));
                        if (File.Exists(exe)) File.SetUnixFileMode(exe, File.GetUnixFileMode(exe) | UnixFileMode.UserExecute);
                    }
                Directory.Move(temp, target);
            }
            finally
            {
                File.Delete(temp + ".zip");
                if (Directory.Exists(temp)) Directory.Delete(temp, true);
            }
            return target;
        }
        finally { Download.Release(); }
    }

    public static bool IsNewerFolder(string path)
    {
        string tag = Path.GetFileName(path).Replace("Server_Qcha.Bot-", "").Replace("-win-x64", "").Replace("-linux-x64", "");
        return Valid(tag) && Order(tag) > Order(Version);
    }

    public static string? Active(string component)
    {
        string marker = Path.Combine(Root, component + ".active");
        if (!File.Exists(marker)) return null;
        var folder = File.ReadAllText(marker);
        return File.Exists(Path.Combine(folder, Exe(component))) ? folder : null;
    }

    public static void Activate(string component, string folder)
    {
        Directory.CreateDirectory(Root);
        string marker = Path.Combine(Root, component + ".active");
        File.WriteAllText(marker + ".tmp", folder);
        File.Move(marker + ".tmp", marker, true);
    }
}
