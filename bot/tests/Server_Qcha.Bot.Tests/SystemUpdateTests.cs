using Server.Qcat.LocalAdmin;
using System.Text.Json;

namespace Server_Qcha.Bot.Tests;

public class SystemUpdateTests
{
    [Fact]
    public void VersionOrder_StableFollowsBeta_AndBetaNumbersAreNumeric()
    {
        var sorted = new[] { "v2.4.4-beta.2", "v2.4.4-beta.10", "v2.4.4", "v2.4.5-beta.1" };
        Assert.Equal(sorted, sorted.Reverse().OrderBy(ReleasePackages.Order));
        Assert.False(ReleasePackages.Valid("nightly"));
        Assert.False(ReleasePackages.Valid("v2.4.4/../../tmp"));
    }

    [Fact]
    public void Release_MatchesOwnPlatformAndDistinctPluginVersions()
    {
        string platform = OperatingSystem.IsWindows() ? "win" : "linux";
        var release = JsonSerializer.Deserialize<ProductRelease>($$"""
            {"tag_name":"v2.4.4-beta.5","prerelease":true,"draft":false,"assets":[
                {"name":"Server_Qcha.Bot-v2.4.4-beta.2-{{platform}}-x64.zip","browser_download_url":"old"},
                {"name":"Server_Qcha.Bot-v2.4.4-beta.5-{{platform}}-x64.zip","browser_download_url":"current"},
                {"name":"Server_Qcha-LabAPI-v2.4.0.zip","browser_download_url":"stable"},
                {"name":"Server_Qcha-LabAPI-scpsl-15-public-beta-v2.4.1.zip","browser_download_url":"beta"}
            ]}
            """, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal("current", release.Package?.Url);
        Assert.Equal("2.4.0", release.Plugin(false).Version);
        Assert.Equal("2.4.1", release.Plugin(true).Version);
        Assert.Equal("beta", release.Plugin(true).Asset?.Url);
    }

    [Fact]
    public void LegacyBetaPlugin_UsesPluginVersionInsteadOfSteamBuild()
    {
        var release = new ProductRelease("v2.4.4-beta.4", false, true,
            [new ReleaseAsset("Server_Qcha-LabAPI-scpsl-15-public-beta-27216658.zip", "beta")]);
        Assert.Equal("2.4.0", release.Plugin(true).Version);
        Assert.Null(release.Plugin(false).Asset);
    }
}
