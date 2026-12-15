# Security Checklist & Building from Source

## Production Security Baseline

1. **Strong Random Tokens**: Generate distinct 24+ character random strings for `LocalAdmin:DaemonToken` and `SocketServer:AuthToken` (matching `auth_token` in every plugin's `config.yml`). Never leave tokens blank or on the legacy default `QchaSecret_123`.
2. **Loopback by Default (`127.0.0.1`)**: Keep `:10090`, `:10087`, `:10088`, and MySQL `:3306` bound to `127.0.0.1` on single-host deployments; expose `:8080` through an HTTPS reverse proxy (Nginx / Caddy).
3. **Private Network / VPN for Multi-Host**: Plugin TCP packets are HMAC-SHA256 authenticated with `±120s` anti-replay windows, not TLS-encrypted. Use WireGuard, Tailscale, or cloud VPC networking for cross-host traffic.
4. **Explicit QQ Admin Whitelists**: Populate `Bot:AdminUserIds` or `OfficialQq:AdminOpenIds` so administrative commands ignore group admin titles and strictly check explicit operator IDs.
5. **Never Commit Secrets**: Keep credentials exclusively in `appsettings.Local.json` (git-ignored), environment variables, or `data/`.

## Building from Source

The repository pins the **.NET 8 SDK** via `global.json`.

### Publish Self-Contained Bot & Daemon Archives

```powershell
./bot/scripts/Publish-Release.ps1 -Runtime win-x64 -OutputDirectory dist/bot-win-x64
./bot/scripts/Publish-Release.ps1 -Runtime linux-x64 -OutputDirectory dist/bot-linux-x64
```

### Build the LabAPI Plugin (`server-labapi/`)

Point `SCPSL_REFERENCES` to your local dedicated server's `SCPSL_Data/Managed` directory (build stable and 15.0 Public Beta targets in clean separate outputs):

```powershell
$env:SCPSL_REFERENCES = "C:\path\to\SCPSL_Data\Managed"
dotnet restore server-labapi/Server_Qcha.csproj
dotnet build server-labapi/Server_Qcha.csproj -c Release
```

### Run Automated Tests

```powershell
cd bot
dotnet test tests/Server_Qcha.Bot.Tests/Server_Qcha.Bot.Tests.csproj -c Release
```

Live MySQL tests (`LiveDatabaseTests`) are skipped automatically unless both `QCHA_RUN_LIVE_DB_TESTS=1` and a dedicated read-only `QCHA_TEST_MYSQL_CONNECTION_STRING` are explicitly injected.
