using System.Text.Json.Serialization;
using Server.Qcat.Configuration;

namespace Server.Qcat.LocalAdmin.Models;

// ==================== 请求体 ====================

public sealed record LocalStopRequest(bool? Force);
public sealed record LocalRestartRequest(bool? Force);
public sealed record LocalConsoleRequest(string? Command);
public sealed record LocalHeartbeatRequest(bool? Enabled);
public sealed record LocalConsoleLevelRequest(string? Level);

/// <summary>
/// 新增/修改服务器的请求体。字段可空：缺省即采用 <see cref="LocalServerDefinition"/> 的默认值。
/// PUT 语义为整体替换，前端提交完整表单。
/// </summary>
public sealed record LocalServerSaveRequest(
    string? Id,
    string? Name,
    string? ExecutablePath,
    string? WorkingDirectory,
    int? GamePort,
    string? ExtraArguments,
    bool? AutoStart,
    bool? EnableHeartbeat,
    int? HeartbeatSpanMaxThreshold,
    int? HeartbeatRestartInSeconds,
    bool? RestartOnCrash,
    int? RestartLimit,
    int? RestartTimeWindowSeconds,
    int? GracefulStopTimeoutSeconds,
    int? LaToSlBufferSize,
    int? SlToLaBufferSize,
    bool? DisableAnsiColors,
    bool? RedirectStandardStreams,
    string? ConsoleLevel,
    string? InstallDirectory = null,
    string? BetaBranch = null,
    int? MemoryRestartLimitMb = null);

/// <summary>
/// 通过 SteamCMD 更新服务端的请求体。
/// <para><see cref="BetaBranch"/>：null = 沿用配置；"" 或 "public" = 正式版；其它为 Steam beta 分支名。</para>
/// <para><see cref="RestartAfter"/>：null = 更新前在运行则更新后自动启动（仅「立即更新」有意义；回合结束更新总会重新启动）。</para>
/// <para><see cref="Mode"/>：auto（默认：运行中→暂存并在回合结束时切换，空闲或已停止→直接应用）/ roundEnd（总是等回合结束）/ now（立即停服更新）。</para>
/// </summary>
public sealed record LocalUpdateRequest(
    string? BetaBranch = null,
    bool? RestartAfter = null,
    bool? Validate = null,
    string? Mode = null,
    string? BetaPassword = null);

// ==================== 响应体 / DTO ====================

public sealed record ConsoleLineDto(
    long Seq,
    DateTime Time,
    string Kind,
    byte Color,
    string ColorName,
    string ColorHex,
    string Text);

public sealed record LocalPollResult(
    LocalServerStatus Status,
    long FirstSeq,
    long LastSeq,
    bool Truncated,
    IReadOnlyList<ConsoleLineDto> Lines);

public sealed record LocalSaveResult(
    bool Success,
    string? Response,
    string? Error,
    string? Warning);

public sealed record LocalConsoleLevelResult(
    bool Success,
    string? Response,
    string? Error,
    string? Warning);

public sealed record LocalGlobalConfigDto(
    int ConsoleBufferLines,
    string LogDirectory,
    bool WriteLogFiles,
    int LogExpirationDays,
    string DefaultExecutablePath);

public sealed record LocalServerConfigSummaryDto(
    string Id,
    string Name,
    int GamePort,
    string ConsoleLevel,
    bool AutoStart);

public sealed record LocalConfigInfo(
    bool Enabled,
    string ContentRoot,
    string ServersConfigPath,
    bool ServersConfigExists,
    string Source,
    int ServerCount,
    LocalGlobalConfigDto Global,
    IReadOnlyList<LocalServerConfigSummaryDto> Servers);

public sealed record ConsoleLevelDescription(string Key, string Label);

public sealed record LocalAdminListResult(
    bool Enabled,
    int Total,
    string Source,
    string ConfigPath,
    IReadOnlyList<ConsoleLevelDescription> ConsoleLevels,
    IReadOnlyList<LocalServerStatus> Servers,
    IReadOnlyList<LocalServerDefinition> Definitions);

public sealed record DaemonPingResult(
    string Status,
    string Version,
    int Pid,
    int ServerCount,
    int RunningCount);

public sealed record DaemonStatusResult(
    bool Online,
    string Status,
    string Version,
    int? Pid,
    DateTime? StartTime,
    double UptimeSeconds,
    double MemoryWorkingSetMb,
    double MemoryPrivateMb,
    int ThreadCount,
    int ServerCount,
    int RunningServerCount,
    string ListenUri,
    string? Message = null,
    int? HostPid = null);

public sealed record ScpslDiscoveryDto(
    string Recommended,
    IReadOnlyList<string> Candidates,
    IReadOnlyList<string> SteamRoots,
    IReadOnlyList<string> Probed);

// ==================== SteamCMD 更新 ====================

public sealed record UpdateLogLineDto(long Seq, DateTime Time, string Level, string Text);

/// <summary>
/// 一台服务器最近一次（或正在进行的）更新任务状态。
/// State：idle / queued / staging（复制到暂存目录）/ updating（SteamCMD 下载）/ pending（等待回合结束）/
/// applying / stopping / starting / verifying（启动检查）/ rollingback /
/// succeeded / failed / canceled / rolledback（新版本启动失败，已自动回滚）。
/// Mode：staged（暂存 + 切换，可等回合结束）/ inplace（直接更新安装目录，需停服）/ rollback（手动回滚任务）/ auto（尚无任务）。
/// TriggerReason：roundRestart / idle / timeout / forceNow / exit / userStopped / stopped / cancel。
/// </summary>
public sealed record LocalUpdateStatus(
    string ServerId,
    string State,
    bool Active,
    DateTime? StartedAt,
    DateTime? FinishedAt,
    string? BetaBranch,
    bool Validate,
    bool RestartAfter,
    bool WasRunning,
    int? ExitCode,
    string? Message,
    string? Error,
    string? RequestedBy,
    IReadOnlyList<UpdateLogLineDto> Lines,
    string? ProgressPhase,
    double? ProgressPercent,
    // ---- 回合结束热更新 ----
    string Mode,
    string? StagingDirectory,
    string? LiveBuildId,
    string? StagedBuildId,
    DateTime? PendingSince,
    DateTime? PendingDeadline,
    string? TriggerReason,
    bool RollbackAvailable,
    string? RollbackDirectory,
    // ---- 环境预检（每次查询时重新计算） ----
    string SteamCmdPath,
    bool SteamCmdFound,
    string InstallDirectory,
    bool InstallDirectoryExists,
    string DefaultBetaBranch,
    int SteamAppId,
    string DefaultMode = "auto",
    int PendingTimeoutMinutes = 60,
    LocalUpdateVersion? Version = null,
    string? SteamCmdError = null,
    IReadOnlyList<string>? SharedInstallServers = null,
    IReadOnlyList<SteamBranch>? Branches = null,
    IReadOnlyDictionary<string, string>? DefaultBranches = null);

public sealed record SteamBranch(string Name, string? BuildId, bool PasswordRequired);

public sealed record LocalUpdateVersion(string Branch, bool Checking, string? LatestBuildId = null, string? Error = null);

public sealed record LocalUpdateStartResult(
    bool Success,
    string? Response,
    string? Error,
    LocalUpdateStatus? Status);

public sealed record LocalUpdateBatchRequest(string[]? ServerIds, LocalUpdateRequest? Update);
public sealed record LocalUpdateBatchItem(string ServerId, string Name, string State, string? Message = null);
public sealed record LocalUpdateBatchStatus(Guid? Id, bool Active, bool CancelRequested, IReadOnlyList<LocalUpdateBatchItem> Items);
public sealed record LocalUpdateBatchResult(bool Success, string? Error, LocalUpdateBatchStatus? Status);

public sealed record LocalUpdateScheduleRequest(string[]? ServerIds, string? DailyAt, DateTimeOffset? UpdateAt, string? Mode, bool AutoUpdate = false,
    string? BetaBranch = null, string? BetaPassword = null);
public sealed record LocalUpdateSchedule(
    Guid Id, string[] ServerIds, string? DailyAt, DateTimeOffset? UpdateAt, string Mode, bool AutoUpdate,
    string? RequestedBy, DateTimeOffset CreatedAt, DateTimeOffset? LastRunAt = null, LocalUpdateBatchItem[]? Results = null,
    string? BetaBranch = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BetaPassword = null);
public sealed record LocalUpdateSchedules(string TimeZone, IReadOnlyList<LocalUpdateSchedule> Schedules, IReadOnlyList<Guid> RunningIds);
public sealed record LocalUpdateScheduleResult(bool Success, string? Error = null);
