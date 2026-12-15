# Web Panel & Standalone Daemon Guide

**Server_Qcha (Qridge)** replaces official command-line `LocalAdmin` with a decoupled standalone supervisor (`Server_Qcha.Daemon`) and a responsive web console (`Server_Qcha.Bot`).

![Qridge Web Panel Modules](/images/panel-modules-en.svg)

![Qridge Web Panel in English](/images/fwqylt-en.png)

## Standalone Daemon & Hang Recovery

- **Process Decoupling**: `Server_Qcha.Daemon` acts as the direct parent of `SCPSL.exe` / `SCPSL.x86_64`, implementing the native `-console`, `-id`, and `-heartbeat` TCP protocol. Restarting or upgrading `Server_Qcha.Bot` never interrupts running game rounds.
- **Hot-Swappable Management Process (`v2.4.4-beta.5+`)**: Separates the persistent Host (holding game handles) from the management process so management logic can be hot-restarted with a 15-second drain window.
- **Heartbeat State Machine & Circuit Breaker**: Grants an **80-second** startup grace period (`AwaitingFirstHeartbeat`), monitors `0x17` main-thread heartbeats with a **30-second** hang timeout, and enforces a sliding-window crash limiter (**max 4 automatic restarts within 480 seconds**).
- **Round-End Memory Reclaim**: Defaults to `2048 MiB` per instance. After 10 minutes of uptime, three consecutive 15-second samples over the limit schedule a native `rnr` (`RestartNextRound`) restart so players automatically reconnect at round end.

## Staged SteamCMD Updates & Auto-Rollback

```mermaid
flowchart LR
  Stage["1. Copy install to .qcha-staging"] --> Update["2. SteamCMD download target branch"]
  Update --> Mode{"3. Switch policy"}
  Mode -->|"Idle / Immediate"| Swap["4. Atomic swap + deduplicated backup"]
  Mode -->|"Players online (auto / roundEnd)"| RNR["Send restartnextround"]
  RNR --> Swap
  Swap --> Health{"5. 180s heartbeat check"}
  Health -->|"Healthy"| Ok["Update complete (7-day rollback kept)"]
  Health -->|"Exit or no heartbeat"| Revert["Automatic rollback to previous build"]
```

- Supports single-server, batch queue, daily scheduled checks, one-time booked updates, and password-protected Steam beta branches (`v2.4.4-beta.4+`).
- Deduplicates shared build files across instances under `localadmin-backups` with automatic 7-day retention cleanup.

For beta.5 bulk LabAPI plugin updates, automatic rollback is based on the game server startup check. A running game server does not confirm the Qcha command service. Before a bulk rollout, update one port and run a read-only panel query.

## Live Game Admin Editor (`QGA1`)

With `game-admin.manage` panel permission and `0Harmony.dll` deployed alongside the LabAPI plugin:
- Read and visually edit `config_remoteadmin.txt` administrators, group badges, permission flags, plugin permission nodes (`tools.*`), and per-admin overrides;
- Copy permission groups across servers in one click;
- Apply changes live in memory—including revoking an online admin's access without restarting the game server.

## RBAC Permissions, Audit & Operations API

| Permission | Scope |
| --- | --- |
| `servers.view` | View overview metrics, 24h player trends, and server status |
| `servers.control` | Interactive console, start/stop/restart, and SteamCMD updates |
| `game-admin.manage` | Manage in-game administrators and permission groups (`QGA1`) |
| `accounts.manage` | Manage panel accounts, RBAC roles, and `/api/ops/v1` Bearer tokens |

Every control action via UI or `/api/ops/v1` is recorded in the immutable audit log with operator, timestamp, target instance, command, result, and client IP.
