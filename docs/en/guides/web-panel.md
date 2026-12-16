<div align="center">

<img src="../../../assets/readme/doc-guides-en.svg" width="100%" alt="Server_Qcha documentation: Operating guides.">

</div>

[Documentation index](../../../docs/README.md) · [Project homepage](../../../README.md) · [简体中文](../../zh-CN/guides/web-panel.md)

# Web Panel and Standalone LocalAdmin Daemon

[English documentation index](../README.md) · [简体中文](../../zh-CN/guides/web-panel.md)

Server_Qcha (Qridge) provides a web operations hub for SCP: Secret Laboratory and a standalone supervisor designed to replace the official LocalAdmin command window for managed servers.

## Why use Qridge instead of the official LocalAdmin?

The official `LocalAdmin.exe` presents one terminal window per server, requires RDP or SSH for remote operations, ties the game process to the controlling process, grants broad console access, and does not provide historical player or resource charts. Qridge provides one browser interface, multiple administrators with scoped permissions, process recovery, history, and audit records.

| Capability | Official LocalAdmin | Qridge |
|---|---|---|
| Interface | Local CLI window | Desktop and mobile web console |
| Process lifecycle | Closing the window disconnects the game | Independent daemon keeps supervised servers running when the panel restarts |
| Multi-server control | Separate window per server | Central management panel |
| Remote access | RDP/SSH | Browser from authorized devices |
| Recovery | Basic restart | Heartbeat FSM, silent-hang detection, and restart limits |
| Monitoring | No resource history | Memory, PID, uptime, threads, and player trends |
| Logs | Terminal output | Buffered web console, ANSI colors, and filtering |
| Permissions | Console users have broad control | Granular RBAC and audit history |

## Standalone daemon architecture

`Server_Qcha.Daemon.exe` supervises `SCPSL.exe`, supplies its own PID through the game's `-id` parameter, and maintains the console pipe. `Server_Qcha.Bot.exe` hosts the web panel and QQ integrations and talks to the daemon through its authenticated internal HTTP endpoint, normally `127.0.0.1:10090`. Restarting or upgrading the bot therefore does not stop game servers held by the daemon.

```mermaid
graph LR
  Daemon[Server_Qcha.Daemon.exe]
  Game[SCPSL.exe]
  Bot[Server_Qcha.Bot.exe]
  Web[Browser or phone]
  Daemon -->|Console pipe and daemon PID| Game
  Web <-->|HTTP 8080| Bot
  Bot <-->|Authenticated /api/daemon/*| Daemon
  Bot -.->|Restart or upgrade| Safe[Daemon and game servers keep running]
```

The daemon recreates the LocalAdmin protocol behavior needed by the game: allocates a TCP console port per server, starts the game with `-console`, `-id`, and `-heartbeat` parameters, parses output frames and ANSI codes into an in-memory ring buffer, and forwards console commands as protocol frames.

## Heartbeat and crash recovery

The heartbeat state machine waits through an initial grace period (80 seconds by default), then tracks the game's main-thread heartbeat (`0x17`). If the heartbeat exceeds its threshold (30 seconds by default), the daemon treats the server as silently hung, stops the unresponsive process, and starts it again.

To prevent an invalid config or crashing plugin from causing an endless restart loop, the daemon allows up to four consecutive restarts in a rolling 480-second window by default. When the limit is reached, automatic recovery pauses and reports the failure. An administrator can inspect logs, fix the cause, and manually restart the server in the panel.

## Web panel modules

### 1. Daemon monitor

Administrators can open **系统更新** in the header. The panel checks GitHub Releases at startup and every six hours. Select stable or include beta releases, then confirm each installation. Upgrade the panel and daemon together during a maintenance window for the first installation.

During a joint update, the Host retains the previous management process until the new panel starts. Failure or a three-minute confirmation timeout restores the previous worker. Compatible builds can switch back to stable directly. For an incompatible version or required Host replacement, stop all servers and back up settings and data. Extract the full package to a fresh directory and migrate settings and data excluding `data/system-updates`.

The persistent Host keeps game processes and console connections alive while the management process switches versions. Updating the Host itself still requires downtime. In standalone mode a panel update briefly disconnects the web interface and QQ. Refresh and sign in again. Keep the original working directory and `data/system-updates`. Update embedded installations manually during maintenance.

Select per-port LabAPI installations to download plugin files and restart at idle, round end or the configured SteamCMD timeout. Set `LocalAdmin:LabApiDirectory` on the host for a custom LabAPI root. The updater reads `plugin_paths` and `dependency_paths` from each `LabApi-<port>.yml`, including custom relative directories. Each shared DLL appears once. Stop all servers sharing it, including unmanaged instances, before updating. Resolve duplicate port installs or incompatible game builds first. Backups are stored under `data/system-updates/plugin-backup/<plugin-subdirectory>`.

The **Server Processes** page displays daemon online state and PID, physical working-set memory, private bytes, formatted uptime, active threads, and the number of managed/running game servers. Administrators can start the daemon, stop it after a confirmation that all supervised servers will stop, restart the management process while keeping the game host running, or refresh its status.

### 2. Server overview

The dashboard summarizes total players, today's peak, and managed-server count. A background sampler builds a 24-hour player trend while filtering the `Dedicated Server` placeholder. A load matrix shows each server's port, process state, online/max count, and connection latency.

### 3. LocalAdmin process management

A graphical matrix shows each local instance's PID, CPU, memory, uptime, and heartbeat recovery state. Controls include start, stop, safe restart, and force termination.

**Update server (SteamCMD):** the "更新服务器" button runs
`steamcmd +force_install_dir <dir> +login anonymous +app_update 996560 [-beta <branch>] validate +quit`
after a confirmation, against a staging copy of the install (`<install>.qcha-staging`) so a running server keeps serving players during the download. Once downloaded, the "切换时机" (apply timing) decides when to swap: **auto** (default) applies immediately if the server is idle (no players) or stopped, otherwise sends `restartnextround` and shows "等待回合结束后更新" until the current round ends and the game restarts itself, at which point the staging directory is swapped in and the new build is started; **roundEnd** always waits for the round end; **now** stops and swaps right away. While pending you can "立即更新" (apply now; players disconnect) or "取消更新" (undo `restartnextround`, delete staging); after `UpdatePendingTimeoutMinutes` it applies anyway. If the downloaded build equals the live one, nothing restarts.

The update dialog loads Steam branches for single, batch, daily and scheduled updates. Protected branches require a password. Scheduled passwords are stored in plain text in `localadmin-update-schedules.json` on the host. An explicit branch follows its target build even when its build number is lower. Inherited defaults only upgrade to higher builds.

The host stores one previous build per installation. Identical files are shared by app and build in `localadmin-backups` beside the host configuration. Keep this directory together with the per-install differences and index in `<install>.qcha-rollback`. Expired backups are removed on startup and hourly (`LocalAdmin:UpdateBackupRetentionDays` defaults to 7). Unreferenced builds are removed automatically. If startup fails during `UpdateHealthCheckSeconds`, the host restores the previous build and removes the failed copy after restart succeeds. Use "回滚到上一版本" for manual rollback during retention. Needs ~2–3× the install size on disk; if the executable is not inside the install directory, the old stop-then-update-in-place flow is used. Changes written into the install directory between staging and the swap are lost (SCP:SL configs and plugins live under `~/.config/SCP Secret Laboratory` and are unaffected). SteamCMD output streams into the dialog and the server console. Only one update per server at a time (SteamCMD runs across servers are queued), and manual start/restart/edit are blocked while updating. Requires `server.control`; audited as `localadmin.update` and `localadmin.update-cancel` / `-apply-now` / `-rollback`. Configure `LocalAdmin:SteamCmdPath` / `UpdateBetaBranch`; per-server install directory and branch are in the server's edit dialog.

### 4. Multi-server interaction and console

Select a server to send an operation and view its response. The online-player dialog shows nickname, role, latency, and SteamID. Quick operations support kicking/banning a player and broadcasting to a server.

### 5. Mobile layout

At viewport widths of 768 px or less, the interface switches to a touch layout: the fixed sidebar becomes a hamburger menu and slide-out navigation drawer; cards reflow into one or two columns and dialogs fit within 94vw.

### 6. Multi-account RBAC

Multiple administrators can be signed in concurrently, including the same account on different devices. Module permissions include `servers.view`, `servers.control`, `accounts.manage`, and `game-admin.manage` (see section 9).

### 7. Audit log

Web/API management actions record the actor, timestamp, target server, command, result, and source client IP.

### 8. Live log-level changes

The logging level can be changed between Trace, Debug, Information, Warning, and Error while running; no process restart is required.

### 9. Game administrators

The panel manages the in-game administrators and permission groups directly, replacing manual editing of `config_remoteadmin.txt` on each game server.

- Existing administrators and permission groups are read from each server's `config_remoteadmin.txt`, edited in the panel, and written back; the game server keeps loading the same file.
- Permissions are granted item by item per administrator or group. A group carries a badge text and color that apply to every member.
- Plugin permission nodes (for example `tools.*`) support per-node allow/deny rules plus a master switch. When the switch is off, the permission check rejects the node outright, and inheritance or wildcards cannot re-grant it.
- Per-user overrides add allow/deny rules to a single administrator without changing the group, and are preserved when the group is edited.
- Permission groups can be copied to other servers, which keeps a cluster on one permission scheme.
- Changes are applied live by the plugin. Revoking an online administrator takes effect immediately, with no game-server restart.
- The entry point requires the `game-admin.manage` panel permission. The built-in administrator holds it by default; other accounts are granted it under Account Management (section 6).
- Only LabAPI is supported as of v2.4.4-beta.3. Follow the [plugin guide](plugin-guide.md) to install matching dependencies, including `0Harmony.dll` for live configuration changes.

Copyright 2025 hmyhserver.top
