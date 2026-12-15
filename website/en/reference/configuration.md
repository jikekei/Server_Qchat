# Configuration Reference

Configuration loads in ascending precedence: `appsettings.json` -> `appsettings.Local.json` (git-ignored, recommended for secrets) -> OS environment variables (`Section__Key`) -> runtime panel overrides in `data/`.

## Default Ports & Directories

| Port / Path | Component | Default Bind | Purpose |
| --- | --- | --- | --- |
| `TCP 8080` | `Server_Qcha.Bot` | `127.0.0.1` | Web panel & `/api/ops/v1` REST API |
| `TCP 10090` | `Server_Qcha.Daemon` | `127.0.0.1` | Internal HTTP daemon management API |
| `TCP 10087` (+N) | LabAPI Plugin | `127.0.0.1` | Command channel & `QGA1` Game Admin frames |
| `TCP 10088` | `Server_Qcha.Bot` | `127.0.0.1` | Plugin registration, heartbeats, and `.ac` alerts |
| `TCP 6700` | NapCatQQ | `127.0.0.1` | OneBot 11 forward WebSocket |
| `data/` | `Server_Qcha.Bot` | Directory | SQLite DB, hashed API tokens, MySQL `.sql.gz` backups |
| `localadmin-logs/` | `Server_Qcha.Daemon` | Directory | Full raw console log archives per instance & date |

## Core `appsettings.Local.json` Keys

| Key | Type | Default | Description |
| --- | --- | --- | --- |
| `WebPanel:Host` | `string` | `"127.0.0.1"` | Bind address (`"0.0.0.0"` for remote access behind firewall/proxy) |
| `WebPanel:Port` | `int` | `8080` | HTTP port for the web panel |
| `WebPanel:SessionMinutes` | `int` | `480` | Login session expiration in minutes |
| `WebPanel:ResetBuiltInPasswordOnStartup` | `bool` | `false` | Set `true` temporarily to reset and print a new `admin` password |
| `LocalAdmin:Mode` | `string` | `"Daemon"` | `"Daemon"` (recommended zero-drop) or `"Embedded"` |
| `LocalAdmin:DaemonUri` | `string` | `"http://127.0.0.1:10090"` | Internal HTTP URI of `Server_Qcha.Daemon` |
| `LocalAdmin:DaemonToken` | `string` | `""` | Shared secret between Bot and Daemon (use 24+ random chars) |
| `LocalAdmin:AutoStartDaemon` | `bool` | `true` | Auto-spawn daemon if not running when Bot starts |
| `LocalAdmin:UpdateDefaultMode` | `string` | `"auto"` | SteamCMD switch timing: `"auto"`, `"roundEnd"`, or `"now"` |
| `LocalAdmin:UpdateHealthCheckSeconds` | `int` | `180` | Post-update heartbeat window before auto-rollback triggers |
| `LocalAdmin:UpdateBackupRetentionDays` | `int` | `7` | Retention days for deduplicated rollback backups |
| `Bot:Mode` | `string` | `"NapCat"` | `"NapCat"`, `"Official"`, `"Both"`, or `"None"` |
| `Bot:AdminUserIds` | `long[]` | `[]` | Strict QQ number whitelist for admin commands in NapCat mode |
| `OfficialQq:AdminOpenIds` | `string[]` | `[]` | Strict `UserOpenId` whitelist for admin commands in Official mode |
| `SocketServer:Ports` | `int[]` | `[ 10087 ]` | List of plugin command ports across game servers |
| `SocketServer:NotificationPort` | `int` | `10088` | Inbound port receiving plugin heartbeats and `.ac` alerts |
| `SocketServer:AuthToken` | `string` | `""` | Shared HMAC-SHA256 secret matching plugin `auth_token` |
| `MySql:ConnectionString` | `string` | `""` | MySQL connection string for bindings, stats, bans, and backups |
