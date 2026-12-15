# LabAPI Plugin & MySQL Integration

::: warning LabAPI-Only Policy Since v2.4.4-beta.3
Starting with `v2.4.4-beta.3`, Server_Qcha exclusively supports and distributes **LabAPI** plugins. Remove any legacy EXILED `Server_Qcha.dll` on the same server port before migrating—existing `config.yml` keys remain 100% compatible.
:::

## Package & Dependency Directory Matrix

| SCP:SL Server Version | LabAPI Version | Plugin ZIP | `Server_Qcha.dll` Path | Bundled `dependencies/` Path |
| --- | --- | --- | --- | --- |
| **SCP:SL 15.0 Public Beta** | Bundled `1.2.0` | `Server_Qcha-LabAPI-scpsl-15-public-beta-*.zip` | `LabAPI/plugins/<port>/` | **`LabAPI/dependencies/<port>/`** |
| **Stable SCP:SL (14.x)** | `1.1.7` | `Server_Qcha-LabAPI-v2.4.0.zip` | `LabAPI/plugins/<port>/` | **`LabAPI/plugins/<port>/dependencies/`** |

Always deploy `0Harmony.dll` and MySQL connector dependencies from the same ZIP archive so live Game Admin (`QGA1`) and database integration load cleanly.

## Plugin `config.yml` Example

Generated on first launch at `LabAPI/configs/<port>/Server_Qcha/config.yml`:

```yaml
tcp_port: 10087
ip: 127.0.0.1
server_name: Server 1
bot_ip: 127.0.0.1
bot_port: 10088
auth_token: YourMatching24CharRandomSecretToken
debug: false
database_connection_string: "Server=127.0.0.1;Port=3306;Database=scpsl;User ID=qcha_game;Password=STRONG_PASS;"
database_player_stats_enabled: true
```

## MySQL Player Stats, Database Bans & Daily Backups

- **One-Click Schema Setup**: Configure `MySql:ConnectionString` on `Server_Qcha.Bot` and click **Initialize Database Tables** under **Database Management** to create `PlayerData` and `BanPlayerData`.
- **Least-Privilege Game Account**: Grant the plugin's MySQL user only `SELECT, INSERT, UPDATE` on `PlayerData` and `SELECT` on `BanPlayerData`. Players with SCP:SL **Do Not Track (DNT)** enabled are automatically excluded from statistics.
- **~5s Cross-Server Ban Enforcement**: Bans added in the web panel (e.g., `76561198000000000@steam`) are checked on join and during live patrols using database server time, kicking banned accounts within ~5 seconds.
- **Automated Daily `.sql.gz` Backups (`v2.4.3+`)**: Runs automatically at **03:00 local host time** (with catch-up on next startup if offline), auto-downloads official `mysqldump` to `data/tools/` if missing on Windows/Linux x64, and retains the last **5 daily**, **5 monthly**, and **all yearly** compressed backups in `data/mysql-backups/`.
