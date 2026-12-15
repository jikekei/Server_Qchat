# FAQ & Troubleshooting

## Web Panel & Access

### Cannot reach the web panel from another device or phone?
1. Change `WebPanel:Host` in `appsettings.Local.json` from `"127.0.0.1"` to `"0.0.0.0"` (or put Nginx / Caddy in front of `127.0.0.1:8080`) and restart `Server_Qcha.Bot`.
2. Allow inbound `TCP 8080` (or `443`) in both your cloud security group and OS firewall.

### Forgot the initial `admin` password?
Stop `Server_Qcha.Bot` (game servers remain online under `Server_Qcha.Daemon`), set `"ResetBuiltInPasswordOnStartup": true` under `WebPanel` in `appsettings.Local.json`, start the bot to print a new password, update your password in **Account Management**, and set `ResetBuiltInPasswordOnStartup` back to `false`.

## Daemon & Game Servers

### Do I still need official `LocalAdmin.exe`?
**No.** `Server_Qcha.Daemon` implements the native LocalAdmin pipe protocol (`-console`, `-id`, `-heartbeat`). Point `ExecutablePath` directly to `SCPSL.exe` or `SCPSL.x86_64`.

### Why did automatic crash recovery pause after 4 crashes?
The sliding-window circuit breaker allows at most **4 automatic restarts within 480 seconds** by default to prevent crash loops from exhausting CPU and disk I/O. Inspect `localadmin-logs/`, fix the underlying server error, and click **Start** in the panel.

## Plugin & QQ Bot

### Commands return `Unauthorized` or time out?
Verify that `SocketServer:AuthToken` and plugin `auth_token` match character-for-character, check NTP clock sync across hosts (`±120s` HMAC replay window), and confirm `tcp_port` is listed in `SocketServer:Ports`.

### Game Admin prompts to upgrade the plugin?
Ensure you deployed the matching LabAPI plugin ZIP along with **`0Harmony.dll`** in the version-appropriate LabAPI dependencies folder (`LabAPI/dependencies/<port>/` on 15.0 Public Beta, or `LabAPI/plugins/<port>/dependencies/` on LabAPI 1.1.7).
