# QQ Bot Dual-Engine Integration

**Server_Qcha (Qridge)** ships a unified command bus supporting **Tencent Official QQ Bot (OpenAPI v2)** and **NapCatQQ (OneBot 11)** simultaneously or with zero-downtime live switching in the web panel (`Official`, `NapCat`, `Both`, or `None`).

## Engine Comparison

| Feature | Official QQ Bot (OpenAPI v2) | NapCatQQ (OneBot 11) |
| --- | --- | --- |
| **Protocol** | Official HTTPS OpenAPI v2 + WebSocket | OneBot 11 forward WebSocket (default `:6700`) |
| **Compliance** | Zero account-ban risk; official Tencent platform | Third-party NTQQ protocol client |
| **Group Trigger** | Requires `@Bot <command>` in groups (no `@` in DMs) | Direct text commands (`cx`, `#1`) without `@` |
| **Command Menu** | One-click `/v2/panels` sync with `only_admin: true` gating | Not supported by OneBot 11 |

## Configuration Examples

### Official QQ Bot (`appsettings.Local.json`)

```json
{
  "Bot": { "Mode": "Official" },
  "OfficialQq": {
    "AppId": "102xxxxxx",
    "ClientSecret": "your_client_secret",
    "Sandbox": false,
    "Intents": 33554432,
    "AdminOpenIds": [ "admin_user_openid" ],
    "AcTargetGroupOpenId": "staff_group_openid"
  }
}
```

### NapCatQQ / OneBot 11 (`appsettings.Local.json`)

```json
{
  "Bot": {
    "Mode": "NapCat",
    "AllowedGroupIds": [ 123456789 ],
    "AdminUserIds": [ 10001, 10002 ],
    "AcTargetGroupId": 123456789
  },
  "GoCqHttp": {
    "WsBaseUri": "ws://127.0.0.1:6700"
  }
}
```

::: warning Explicit Admin Whitelists
Always configure `Bot:AdminUserIds` (NapCat) or `OfficialQq:AdminOpenIds` (Official). Once populated, only listed IDs can run administrative commands regardless of group owner/admin badges.
:::

## Command Reference

| Command | Access | Description |
| --- | --- | --- |
| `help` / `/help` | Everyone | List available bot commands |
| `cx` / `/cx` | Everyone | Query real online player counts across servers (hides empty servers since `v2.4.3`) |
| `info` / `/info` | Everyone | Show round duration (`hh:mm:ss`), faction breakdown, and next respawn wave timer |
| `#<n>` | Everyone | List online players, roles, SteamIDs, and ping on server `n` |
| `/bd <Steam64>` | Everyone | Bind caller's QQ account to a 17-digit Steam64 ID in MySQL |
| `/me` | Everyone | View personal cross-server playtime, kills, and deaths |
| `/bc <n> <text>` | Admin | Broadcast a message to all players on server `n` |
| `/round <n>` | Admin | Restart current round on server `n` (guarded after 60s into a round) |
| `/ban <n> <id> <dur> <reason>` | Admin | Kick or ban an in-round player by PlayerId |
| `/setadmin <n> <id> <group>` | Admin | Assign temporary round RemoteAdmin group |

## In-Game `.ac` Staff Alerts

Players press `~` in-game and run `.ac <reason>`. The LabAPI plugin broadcasts a 10-second alert banner to all online in-game admins and asynchronously pushes an HMAC-signed event to `Server_Qcha.Bot` (`:10088`) for immediate delivery to your configured QQ staff group.
