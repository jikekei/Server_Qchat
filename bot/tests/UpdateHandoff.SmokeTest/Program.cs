using Server.Qcat.LocalAdmin;
using Server.Qcat.LocalAdmin.Models;
using Server.Qcat.Web;

var daemon = Path.GetFullPath(args[0]);
var version = args[1];
var work = Directory.CreateTempSubdirectory("qcha-handoff-");
string original = Environment.CurrentDirectory;
try
{
    Environment.CurrentDirectory = work.FullName;
    var builder = WebApplication.CreateBuilder();
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    await using var app = builder.Build();
    ManagementHost? host = null;
    app.MapGet("/api/daemon/ping", () => new DaemonPingResult("ok", version, Environment.ProcessId, 0, 0));
    app.MapPost("/api/daemon/system/finish/{id:guid}", async (Guid id, bool commit) =>
        await host!.FinishAsync(id, commit) ? Results.Ok() : Results.Conflict());
    await app.StartAsync();
    string url = app.Urls.Single();
    using var management = host = new ManagementHost(url);

    async Task<int> WorkerPid()
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/api/daemon/ping";
        using var body = new MemoryStream();
        context.Response.Body = body;
        await management.ForwardAsync(context);
        body.Position = 0;
        var result = await System.Text.Json.JsonSerializer.DeserializeAsync<DaemonPingResult>(
            body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        return result!.Pid;
    }

    await management.SwitchAsync(daemon, null, default);
    int originalPid = await WorkerPid();
    foreach (bool commit in new[] { false, true })
    {
        var id = Guid.NewGuid();
        await management.SwitchAsync(daemon, version, default, id);
        var candidate = await WorkerPid();
        if (candidate == originalPid || await management.FinishAsync(Guid.NewGuid(), true))
            throw new InvalidOperationException("Unexpected management process or transaction");
        await new PanelUpgrade.Handoff(id, url, management.Key).FinishAsync(commit);
        if (await WorkerPid() != (commit ? candidate : originalPid) ||
            (ReleasePackages.Active("Daemon") != null) != commit)
            throw new InvalidOperationException("Worker or startup path did not follow the panel result");
        Console.WriteLine(commit ? "Joint update committed" : "Joint update rolled back");
    }
    await app.StopAsync();
}
finally
{
    Environment.CurrentDirectory = original;
    // On Windows, killing the management worker can return before its inherited
    // working-directory handle is released. Retry only the cleanup, never the assertions.
    for (int attempt = 0; ; attempt++)
    {
        try
        {
            if (Directory.Exists(work.FullName)) work.Delete(true);
            break;
        }
        catch (IOException) when (OperatingSystem.IsWindows() && attempt < 40)
        {
            await Task.Delay(250);
        }
    }
}
