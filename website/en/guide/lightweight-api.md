# Lightweight Zero-Plugin API Bot (`Server_Qchat_API`)

`Server_Qchat_API` is a standalone lightweight edition designed for server owners who **only want quick player-count lookups in QQ groups** with zero plugins installed on the SCP:SL game server (< 30 MB RAM).

## `Server_Qchat_API` vs Full `Qridge`

| Dimension | `Server_Qchat_API` (Lightweight) | `Server_Qcha / Qridge` (Full Suite) |
| --- | --- | --- |
| **Game Server Plugin** | **Zero plugins required** (queries `api.scplist.kr`) | Requires LabAPI `Server_Qcha.dll` |
| **Web Panel & Daemon** | None | Full Vue 3 panel, standalone daemon, and staged SteamCMD updates |
| **Commands** | Trigger keyword (default `cx`) for multi-server counts | Full queries, player lists, Steam binding, broadcasts, bans, `.ac` alerts |
| **QQ Protocol** | OneBot 11 forward WebSocket (`:6700`) | Official QQ Bot OpenAPI v2 + NapCat (OneBot 11) |

## Setup in 3 Steps

1. Enable OneBot 11 forward WebSocket on port `6700` (`ws.enable: true`) in NapCatQQ.
2. Configure `Server_Qchat_API/appsettings.json` with your servers' public list numeric IDs:

```json
{
  "App": {
    "WsBaseUri": "ws://localhost:6700",
    "CommandKeyword": "cx",
    "DefaultServers": [ 31146, 31150, 31160 ]
  }
}
```

3. Launch `Server_Qchat_API` (or set `SERVER_QCHAT_API_` environment variables for headless operation) and send `cx` in any joined QQ group.
