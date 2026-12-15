# Quick Start & Cross-Platform Deployment

This guide walks you through deploying **Server_Qcha (Qridge)** on Windows or Linux, supervising your SCP:SL dedicated servers under the standalone daemon, and connecting the LabAPI bridge plugin in 5 minutes.

::: tip Need a zero-plugin player-count bot only?
If you only need fast player-count queries in QQ groups without a web panel, process supervisor, or game-server plugins, see the [Lightweight API Bot (`Server_Qchat_API`)](/en/guide/lightweight-api).
:::

## System Requirements

| Component | Requirement | Notes |
| --- | --- | --- |
| **Operating System** | Windows 10/11, Windows Server 2016+, or Linux x64 | Official release ZIPs are **self-contained** with the `.NET 8` runtime bundled |
| **SCP:SL Dedicated Server** | Installed via SteamCMD (AppID `996560`) | Supports both current stable builds and **SCP:SL 15.0 Public Beta** |
| **Plugin Framework** | **LabAPI** (official Northwood plugin framework) | Starting with `v2.4.4-beta.3`, only LabAPI is supported; remove legacy EXILED plugins first |
| **QQ Engine (Optional)** | Tencent Official QQ Bot (OpenAPI v2) or NapCat (OneBot 11) | Set `Bot:Mode` to `"None"` if you only want the web operations panel |
| **Database (Optional)** | MySQL 8.0+ | Enables QQ-to-Steam bindings, cross-server player stats, live DB bans, and daily backups |

## 4-Step Deployment

### Step 1: Extract and Create `appsettings.Local.json`

Download the self-contained `win-x64` or `linux-x64` package and the matching LabAPI plugin ZIP from [GitHub Releases](https://github.com/jikekei/Server_Qchat/releases). Copy `appsettings.Example.json` to `appsettings.Local.json` (ignored by Git and preserved across upgrades):

```powershell
# Windows PowerShell
Copy-Item appsettings.Example.json appsettings.Local.json
```

```bash
# Linux
cp appsettings.Example.json appsettings.Local.json
chmod +x Server_Qcha.Bot Server_Qcha.Daemon
```

Edit `appsettings.Local.json` and set strong random tokens (**24+ characters**) for both `DaemonToken` and `AuthToken`:

```json
{
  "WebPanel": {
    "Enabled": true,
    "Host": "127.0.0.1",
    "Port": 8080
  },
  "LocalAdmin": {
    "Enabled": true,
    "Mode": "Daemon",
    "DaemonUri": "http://127.0.0.1:10090",
    "DaemonToken": "ReplaceWithStrongRandomDaemonToken24CharsPlus",
    "AutoStartDaemon": true,
    "Servers": [
      {
        "Id": "main",
        "Name": "Server 1",
        "ExecutablePath": "C:\\Program Files (x86)\\Steam\\steamapps\\common\\SCP Secret Laboratory Dedicated Server\\SCPSL.exe",
        "GamePort": 7777,
        "AutoStart": false
      }
    ]
  },
  "SocketServer": {
    "Host": "127.0.0.1",
    "Ports": [ 10087 ],
    "NotificationHost": "127.0.0.1",
    "NotificationPort": 10088,
    "AuthToken": "ReplaceWithStrongRandomPluginToken24CharsPlus"
  }
}
```

### Step 2: Start Services and Sign In

- **Windows**: Run `一键启动(守护+机器人).bat` or launch `Server_Qcha.Bot.exe` directly (`AutoStartDaemon: true` automatically spawns `Server_Qcha.Daemon.exe`).
- **Linux**: Run `./Server_Qcha.Bot`.
- Open `http://127.0.0.1:8080/` and sign in with `admin` and the one-time initial password printed in the startup console, then change your password under **Account Management**.

### Step 3: Install the LabAPI Plugin

1. Place `Server_Qcha.dll` into `LabAPI/plugins/<game_port>/` (under `%APPDATA%/SCP Secret Laboratory/` on Windows or `~/.config/SCP Secret Laboratory/` on Linux).
2. Copy all bundled `dependencies/` DLLs (including `0Harmony.dll`) into:
   - **SCP:SL 15.0 Public Beta**: `LabAPI/dependencies/<game_port>/`
   - **Stable SCP:SL (LabAPI 1.1.7)**: `LabAPI/plugins/<game_port>/dependencies/`
3. Start the game server once from the web panel to generate `LabAPI/configs/<game_port>/Server_Qcha/config.yml`, then match `tcp_port`, `bot_ip`, `bot_port` (`10088`), and `auth_token` with `appsettings.Local.json`.

### Step 4: Verify Connectivity

Confirm that the **Daemon Monitor** card reports online telemetry, live console logs stream in color, the server card reports online player count, and (if QQ is configured) `cx` and `.ac <message>` deliver responses cleanly.

## Network Topologies

```mermaid
graph LR
  Browser["Browser (:8080)"] <--> Bot["Server_Qcha.Bot"]
  Bot <-->|"HTTP :10090 + DaemonToken"| Daemon["Server_Qcha.Daemon"]
  Daemon -->|"Native Pipe (-console / -id / -heartbeat)"| Game["SCPSL Process"]
  Game --- Plugin["LabAPI Plugin"]
  Plugin <-->|"HMAC-SHA256 TCP (:10087 / :10088)"| Bot
```

::: warning Multi-Host Security Boundary
Plugin TCP traffic uses HMAC-SHA256 authentication with `±120s` timestamp & nonce anti-replay checks, **not TLS encryption**. Always route cross-host traffic over a private VPC or VPN (WireGuard / Tailscale) and restrict source IPs with host firewalls.
:::
