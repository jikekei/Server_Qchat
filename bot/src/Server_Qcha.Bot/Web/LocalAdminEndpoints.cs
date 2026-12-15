using Server.Qcat.Configuration;
using Server.Qcat.LocalAdmin;
using Server.Qcat.LocalAdmin.Models;

namespace Server.Qcat.Web;

/// <summary>
/// LocalAdmin 能力的 Web 面板接口。
///
/// 权限：全部要求 <see cref="PanelPermission.ServerControl"/>（server.control）。
/// 审计：所有会产生副作用的操作（启停/重启/下发命令/切换心跳/增删改服务器/更新服务端）都会写入审计日志。
/// 架构：通过 <see cref="ILocalAdminProvider"/> 统一支持 Daemon 独立守护模式与 Embedded 内嵌模式。
/// </summary>
public static class LocalAdminEndpoints
{
    public static void MapLocalAdminApi(this WebApplication app)
    {
        var api = app.MapGroup("/api/local");

        api.MapGet("/servers", ListServersAsync);
        api.MapGet("/executables", FindExecutablesAsync);
        // 对应官方 LocalAdmin 自带指令：lacfg / resave
        api.MapGet("/config", GetConfigAsync);
        api.MapPost("/config/resave", ResaveConfigAsync);
        api.MapPost("/servers", CreateServerAsync);
        api.MapGet("/servers/{id}", GetStatusAsync);
        api.MapPut("/servers/{id}", UpdateServerAsync);
        api.MapDelete("/servers/{id}", DeleteServerAsync);
        api.MapGet("/servers/{id}/poll", PollAsync);

        api.MapPost("/servers/{id}/start", StartAsync);
        api.MapPost("/servers/{id}/stop", StopAsync);
        api.MapPost("/servers/{id}/restart", RestartAsync);
        api.MapPost("/servers/{id}/console", ConsoleAsync);
        api.MapPost("/servers/{id}/console/clear", ClearConsoleAsync);
        api.MapPost("/servers/{id}/heartbeat", HeartbeatAsync);
        api.MapPost("/servers/{id}/console-level", ConsoleLevelAsync);
        api.MapPost("/servers/{id}/cancel-restart", CancelRestartAsync);
        api.MapGet("/servers/{id}/update", GetUpdateStatusAsync);
        api.MapPost("/servers/{id}/update", StartUpdateAsync);
        api.MapPost("/servers/{id}/update/{action}", ControlUpdateAsync);
        api.MapGet("/update-batch", GetUpdateBatchAsync);
        api.MapPost("/update-batch", StartUpdateBatchAsync);
        api.MapPost("/update-batch/{id:guid}/cancel", CancelUpdateBatchAsync);
        api.MapGet("/update-schedules", GetUpdateSchedulesAsync);
        api.MapPost("/update-schedules", AddUpdateScheduleAsync);
        api.MapDelete("/update-schedules/{id:guid}", RemoveUpdateScheduleAsync);
        api.MapGet("/system-updates", async (HttpContext ctx, PanelAuthService auth, CancellationToken ct) =>
        {
            var (_, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.Admin);
            if (error != null) return error;
            return Results.Json(await ctx.RequestServices.GetRequiredService<SystemUpdates>().StatusAsync(ct));
        });
        api.MapPost("/system-updates/check", async (bool beta, HttpContext ctx, PanelAuthService auth, CancellationToken ct) =>
        {
            var (_, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.Admin);
            if (error != null) return error;
            var service = ctx.RequestServices.GetRequiredService<SystemUpdates>();
            await service.CheckAsync(beta, ct);
            return Results.Json(await service.StatusAsync(ct));
        });
        api.MapPost("/system-updates/install", async (ComponentInstall request, HttpContext ctx, PanelAuthService auth, CancellationToken ct) =>
        {
            var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.Admin);
            if (error != null) return error;
            try
            {
                await ctx.RequestServices.GetRequiredService<SystemUpdates>().InstallAsync(request, ct);
                await AuditAsync(ctx, session!.Username, "system.install", request.Component,
                    request.Tag + " " + string.Join(",", request.ServerIds ?? []), true, ct);
                return Results.Json(new { success = true });
            }
            catch (Exception ex)
            {
                await AuditAsync(ctx, session!.Username, "system.install", request.Component, ex.Message, false, ct);
                return Results.BadRequest(new { error = ex.Message });
            }
        });

        api.MapGet("/daemon/status", GetDaemonStatusAsync);
        api.MapPost("/daemon/start", StartDaemonAsync);
        api.MapPost("/daemon/stop", StopDaemonAsync);
        api.MapPost("/daemon/restart", RestartDaemonAsync);
    }

    // ==================== 只读 ====================

    /// <summary>列出托管服务器及其定义。</summary>
    private static async Task<IResult> ListServersAsync(HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (_, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var result = await provider.ListServersAsync(ct);

        return Results.Json(new
        {
            enabled = result.Enabled,
            total = result.Total,
            source = result.Source,
            configPath = result.ConfigPath,
            consoleLevels = result.ConsoleLevels,
            servers = result.Servers,
            definitions = result.Definitions,
        });
    }

    /// <summary>探测本机可能存在的 SCPSL 服务端可执行文件，供「添加服务器」自动预填。</summary>
    private static async Task<IResult> FindExecutablesAsync(HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (_, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var result = await provider.FindExecutablesAsync(ct);

        return Results.Json(new
        {
            recommended = result.Recommended,
            candidates = result.Candidates,
            steamRoots = result.SteamRoots,
            probed = result.Probed,
        });
    }

    private static async Task<IResult> GetStatusAsync(string id, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (_, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var status = await provider.GetStatusAsync(id, ct);
        if (status is null)
            return NotFound(id);

        return Results.Json(status);
    }

    /// <summary>面板轮询：一次请求同时取回最新状态与增量控制台输出。</summary>
    private static async Task<IResult> PollAsync(string id, long? after, int? limit, bool? waitForLines, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (_, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var poll = await provider.PollAsync(id, after, limit, ct, waitForLines == true);
        if (poll is null)
            return NotFound(id);

        ctx.Response.Headers.CacheControl = "no-store";
        return Results.Json(new
        {
            status = poll.Status,
            firstSeq = poll.FirstSeq,
            lastSeq = poll.LastSeq,
            truncated = poll.Truncated,
            nextSeq = poll.Lines.LastOrDefault()?.Seq ?? poll.LastSeq,
            lines = poll.Lines.Where(line => !ConsoleCaptureLevels.TryParseKey(poll.Status.ConsoleLevel, out var level) ||
                !Enum.TryParse<ConsoleLineKind>(line.Kind, true, out var kind) || ConsoleCaptureLevels.ShouldCapture(level, kind, line.Color))
                .Select(ToLineDto).ToList(),
        });
    }

    // ==================== 服务器定义的增删改 ====================

    private static async Task<IResult> CreateServerAsync(LocalServerSaveRequest request, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var result = await provider.CreateServerAsync(request, ct);
        string targetName = !string.IsNullOrWhiteSpace(request.Name) ? request.Name : (request.Id ?? "server");

        await AuditAsync(ctx, session!.Username, "localadmin.server-add",
            $"{targetName} ({request.ExecutablePath}:{request.GamePort})",
            "新增可托管的服务器", result.Success, ct);

        return ToSaveResult(result);
    }

    private static async Task<IResult> UpdateServerAsync(string id, LocalServerSaveRequest request, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var result = await provider.UpdateServerAsync(id, request, ct);
        string targetName = !string.IsNullOrWhiteSpace(request.Name) ? request.Name : id;

        await AuditAsync(ctx, session!.Username, "localadmin.server-update",
            $"{id} → {targetName} ({request.ExecutablePath}:{request.GamePort})",
            "修改服务器配置", result.Success, ct);

        return ToSaveResult(result);
    }

    private static async Task<IResult> DeleteServerAsync(string id, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var result = await provider.DeleteServerAsync(id, ct);

        await AuditAsync(ctx, session!.Username, "localadmin.server-delete", id, "删除服务器配置", result.Success, ct);

        return ToActionResult(result);
    }

    // ==================== 进程控制 ====================

    private static async Task<IResult> StartAsync(string id, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var result = await provider.StartAsync(id, ct);
        await AuditAsync(ctx, session!.Username, "localadmin.start", id, "启动服务器进程", result.Success, ct);
        return ToActionResult(result);
    }

    private static async Task<IResult> StopAsync(string id, LocalStopRequest? request, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        bool force = request?.Force ?? false;
        var result = await provider.StopAsync(id, force, ct);
        await AuditAsync(ctx, session!.Username, "localadmin.stop", id,
            force ? "强制结束服务器进程" : "优雅停止服务器进程", result.Success, ct);
        return ToActionResult(result);
    }

    private static async Task<IResult> RestartAsync(string id, LocalRestartRequest? request, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        bool force = request?.Force ?? false;
        var result = await provider.RestartAsync(id, force, ct);
        await AuditAsync(ctx, session!.Username, "localadmin.restart", id,
            force ? "强制重启服务器进程" : "重启服务器进程", result.Success, ct);
        return ToActionResult(result);
    }

    // ==================== 控制台 ====================

    private static async Task<IResult> ConsoleAsync(string id, LocalConsoleRequest request, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        string command = (request.Command ?? string.Empty).Trim();
        if (command.Length == 0)
            return Results.Json(new { error = "命令不能为空" }, statusCode: StatusCodes.Status400BadRequest);

        if (command.Length > 20000)
            return Results.Json(new { error = "命令过长（上限 20000 字符）" }, statusCode: StatusCodes.Status400BadRequest);

        var result = await provider.SendConsoleAsync(id, command, ct);
        await AuditAsync(ctx, session!.Username, "localadmin.console", id, command, result.Success, ct);
        return ToActionResult(result);
    }

    private static async Task<IResult> ClearConsoleAsync(string id, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var result = await provider.ClearConsoleAsync(id, ct);
        await AuditAsync(ctx, session!.Username, "localadmin.console-clear", id, "清空控制台缓冲", result.Success, ct);
        return Results.Json(new { success = true });
    }

    // ==================== 心跳 ====================

    private static async Task<IResult> HeartbeatAsync(string id, LocalHeartbeatRequest request, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        bool enabled = request.Enabled ?? true;
        var result = await provider.SetHeartbeatAsync(id, enabled, ct);
        await AuditAsync(ctx, session!.Username, "localadmin.heartbeat", id,
            enabled ? "开启静默崩溃检测" : "关闭静默崩溃检测", result.Success, ct);
        return ToActionResult(result);
    }

    // ==================== 本地功能（对应官方 LocalAdmin 自带指令） ====================

    /// <summary>对应官方指令 <c>lacfg</c>：返回当前生效的配置与配置文件路径。</summary>
    private static async Task<IResult> GetConfigAsync(HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (_, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var info = await provider.GetConfigAsync(ct);
        return Results.Json(info);
    }

    /// <summary>对应官方指令 <c>resave</c>：把内存中的配置重写回配置文件（并做一次规范化）。</summary>
    private static async Task<IResult> ResaveConfigAsync(HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var result = await provider.ResaveConfigAsync(ct);

        await AuditAsync(ctx, session!.Username, "localadmin.config-resave", "config",
            "重写配置文件", result.Success, ct);

        return ToActionResult(result);
    }

    // ==================== 控制台显示级别 ====================

    private static async Task<IResult> ConsoleLevelAsync(string id, LocalConsoleLevelRequest request, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var result = await provider.SetConsoleLevelAsync(id, request.Level, ct);

        await AuditAsync(ctx, session!.Username, "localadmin.console-level", id,
            $"控制台显示级别 → {request.Level}", result.Success, ct);

        return Results.Json(new
        {
            success = result.Success,
            response = result.Response,
            error = result.Error,
            warning = result.Warning,
        });
    }

    private static async Task<IResult> CancelRestartAsync(string id, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var result = await provider.CancelRestartAsync(id, ct);
        await AuditAsync(ctx, session!.Username, "localadmin.cancel-restart", id, "中止重启倒计时", result.Success, ct);
        return ToActionResult(result);
    }

    // ==================== SteamCMD 更新服务端 ====================

    private static async Task<IResult> GetUpdateSchedulesAsync(HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (_, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null) return error;
        var result = await provider.GetUpdateSchedulesAsync(ct);
        return result is not null ? Results.Json(result) :
            Results.Json(new { error = "无法读取更新计划，请确认守护进程已更新并在线" }, statusCode: 503);
    }

    private static async Task<IResult> AddUpdateScheduleAsync(LocalUpdateScheduleRequest request, HttpContext ctx,
        PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null) return error;
        var result = await provider.AddUpdateScheduleAsync(request, session!.Username, ct);
        await AuditAsync(ctx, session.Username, "localadmin.update-schedule-add",
            request.ServerIds is null ? "" : string.Join("、", request.ServerIds),
            result.Success ? "创建 SteamCMD 更新计划" : result.Error ?? "", result.Success, ct);
        return Results.Json(result, statusCode: result.Success ? 200 : 400);
    }

    private static async Task<IResult> RemoveUpdateScheduleAsync(Guid id, HttpContext ctx,
        PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null) return error;
        var result = await provider.RemoveUpdateScheduleAsync(id, ct);
        await AuditAsync(ctx, session!.Username, "localadmin.update-schedule-remove", id.ToString(),
            result.Success ? "删除 SteamCMD 更新计划" : result.Error ?? "", result.Success, ct);
        return Results.Json(result, statusCode: result.Success ? 200 : 400);
    }

    private static async Task<IResult> GetUpdateBatchAsync(HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (_, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null) return error;
        var status = await provider.GetUpdateBatchAsync(ct);
        return status is not null ? Results.Json(status) :
            Results.Json(new { error = "无法读取批量更新，请确认守护进程已更新并在线" }, statusCode: 503);
    }

    private static async Task<IResult> StartUpdateBatchAsync(LocalUpdateBatchRequest request, HttpContext ctx,
        PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null) return error;
        var result = await provider.StartUpdateBatchAsync(request, session!.Username, ct);
        await AuditAsync(ctx, session.Username, "localadmin.update-batch", result.Status?.Id?.ToString() ?? "",
            result.Success ? string.Join("、", result.Status!.Items.Select(item => item.ServerId)) : result.Error ?? "", result.Success, ct);
        return Results.Json(result, statusCode: result.Success ? 200 : 400);
    }

    private static async Task<IResult> CancelUpdateBatchAsync(Guid id, HttpContext ctx,
        PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null) return error;
        var result = await provider.CancelUpdateBatchAsync(id, ct);
        await AuditAsync(ctx, session!.Username, "localadmin.update-batch-cancel", id.ToString(),
            result.Success ? "停止后续排队更新" : result.Error ?? "", result.Success, ct);
        return Results.Json(result, statusCode: result.Success ? 200 : 400);
    }

    /// <summary>查询更新任务状态（含 SteamCMD / 安装目录预检与最近的更新日志）。</summary>
    private static async Task<IResult> GetUpdateStatusAsync(string id, string? checkBranch, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (_, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var status = await provider.GetUpdateStatusAsync(id, ct, checkBranch);
        if (status is null)
            return NotFound(id);

        return Results.Json(status);
    }

    /// <summary>
    /// 通过 SteamCMD 更新 SCP:SL 服务端：若在运行会先停止，更新完成后按需重新启动。
    /// 立即返回，进度通过 GET 同一路径轮询。同一台服务器不允许并发更新。
    /// </summary>
    private static async Task<IResult> StartUpdateAsync(string id, LocalUpdateRequest? request, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        request ??= new LocalUpdateRequest();
        var result = await provider.StartUpdateAsync(id, request, session!.Username, ct);

        string branch = request.BetaBranch is null ? "默认分支" : (request.BetaBranch.Trim().Length == 0 ? "public" : request.BetaBranch.Trim());
        await AuditAsync(ctx, session.Username, "localadmin.update", id,
            result.Success
                ? $"SteamCMD 更新服务端（分支 {branch}，方式 {request.Mode ?? "默认"}，更新后{(request.RestartAfter == false ? "不启动" : request.RestartAfter == true ? "启动" : "恢复原状态")}）"
                : $"SteamCMD 更新服务端失败：{result.Error}",
            result.Success, ct);

        return Results.Json(new
        {
            success = result.Success,
            response = result.Response,
            error = result.Error,
            status = result.Status,
        }, statusCode: result.Success ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest);
    }

    /// <summary>更新任务控制：cancel / apply-now / rollback。</summary>
    private static async Task<IResult> ControlUpdateAsync(string id, string action, HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        string normalized = (action ?? "").Trim().ToLowerInvariant();
        string? label = normalized switch
        {
            "cancel" => "取消更新",
            "apply-now" => "立即应用更新（不等待回合结束）",
            "rollback" => "回滚到上一版本",
            _ => null,
        };
        if (label is null)
            return Results.Json(new { error = $"不支持的更新操作：{action}" }, statusCode: StatusCodes.Status400BadRequest);

        var result = await provider.ControlUpdateAsync(id, normalized, session!.Username, ct);
        await AuditAsync(ctx, session.Username, "localadmin.update-" + normalized, id,
            result.Success ? label : $"{label}失败：{result.Error}", result.Success, ct);

        return Results.Json(new
        {
            success = result.Success,
            response = result.Response,
            error = result.Error,
            status = result.Status,
        }, statusCode: result.Success ? StatusCodes.Status200OK : StatusCodes.Status400BadRequest);
    }

    private static async Task<IResult> GetDaemonStatusAsync(HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (_, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var status = await provider.GetDaemonStatusAsync(ct);
        return Results.Json(status);
    }

    private static async Task<IResult> StartDaemonAsync(HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var result = await provider.StartDaemonAsync(ct);
        await AuditAsync(ctx, session!.Username, "localadmin.daemon-start", "daemon", "启动 LocalAdmin 独立守护进程", result.Success, ct);
        return ToActionResult(result);
    }

    private static async Task<IResult> StopDaemonAsync(HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var result = await provider.StopDaemonAsync(ct);
        await AuditAsync(ctx, session!.Username, "localadmin.daemon-stop", "daemon", "关闭 LocalAdmin 独立守护进程", result.Success, ct);
        return ToActionResult(result);
    }

    private static async Task<IResult> RestartDaemonAsync(HttpContext ctx, PanelAuthService auth, ILocalAdminProvider provider, CancellationToken ct)
    {
        var (session, error) = await PanelEndpoints.AuthorizeAsync(ctx, auth, PanelPermission.ServerControl);
        if (error is not null)
            return error;

        var result = await provider.RestartDaemonAsync(ct);
        await AuditAsync(ctx, session!.Username, "localadmin.daemon-restart", "daemon", "重启 LocalAdmin 独立守护进程", result.Success, ct);
        return ToActionResult(result);
    }

    // ==================== 辅助 ====================

    private static object ToLineDto(ConsoleLineDto line) => new
    {
        seq = line.Seq,
        time = line.Time,
        kind = line.Kind,
        color = line.Color,
        colorName = line.ColorName,
        colorHex = line.ColorHex,
        text = line.Text,
    };

    private static IResult NotFound(string id) =>
        Results.Json(new { error = $"本地服务器实例不存在：{id}" }, statusCode: StatusCodes.Status404NotFound);

    private static IResult ToActionResult(LocalAdminResult result) =>
        Results.Json(new { success = result.Success, response = result.Message, error = result.Error });

    /// <summary>保存类操作：失败用 400，成功可带一条非致命提醒（如可执行文件不存在）。</summary>
    private static IResult ToSaveResult(LocalSaveResult result)
    {
        if (!result.Success)
            return Results.Json(new { success = false, response = result.Response, error = result.Error },
                statusCode: StatusCodes.Status400BadRequest);

        return Results.Json(new { success = true, response = result.Response, error = (string?)null, warning = result.Warning });
    }

    private static async Task AuditAsync(HttpContext ctx, string username, string action, string target, string detail, bool success, CancellationToken ct)
    {
        var db = ctx.RequestServices.GetRequiredService<PanelDatabase>();
        await db.AddAuditAsync(new PanelAuditEntry
        {
            Username = username,
            Action = action,
            Target = target,
            Detail = detail,
            Success = success,
        }, ct);
    }
}
