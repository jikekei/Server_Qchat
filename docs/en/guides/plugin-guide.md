<div align="center">

<img src="../../../assets/readme/doc-guides-en.svg" width="100%" alt="Server_Qcha documentation: Operating guides.">

</div>

[Documentation index](../../../docs/README.md) · [Project homepage](../../../README.md) · [简体中文](../../zh-CN/guides/plugin-guide.md)

# SCP:SL LabAPI Plugin Guide

[English documentation index](../README.md) · [简体中文](../../zh-CN/guides/plugin-guide.md)

> Starting with v2.4.4-beta.3, the project supports only LabAPI. EXILED plugins are no longer maintained or distributed. See the [migration notes](../../zh-CN/components/exiled-to-labapi-migration.md) (Chinese).

## Select a plugin

Download the matching ZIP from [Releases](https://github.com/jikekei/Server_Qchat/releases/tag/v2.4.4-beta.4). Remove the legacy EXILED plugin before switching.

| Game version | LabAPI package | Dependency directory |
|---|---|---|
| SCP:SL 15.0 Public Beta | `Server_Qcha-LabAPI-scpsl-15-public-beta-27216658.zip` | `LabAPI/dependencies/<port>/` |
| Older SCP:SL (LabAPI 1.1.7) | `Server_Qcha-LabAPI-v2.4.0.zip` | `LabAPI/plugins/<port>/dependencies/` |

## Install the LabAPI plugin

1. Extract the ZIP and place `Server_Qcha.dll` in `LabAPI/plugins/<port>/`. On Windows, the LabAPI directory is under `%APPDATA%/SCP Secret Laboratory/`.
2. Copy the DLLs from the same package’s `dependencies/` folder to the directory listed above. Live administrator changes require `0Harmony.dll`.
3. Start the server once to generate `LabAPI/configs/<port>/Server_Qcha/config.yml`.

Configure matching ports and a shared token. The main LabAPI keys are `tcp_port`, `ip`, `server_name`, `content_text`, `display_mode`, `bot_ip`, `bot_port`, `auth_token`, `sort_order`, `connect_host`, and `debug`. `display_mode` values: `0` adds query time, `1` adds `content_text`, and `2` returns basic information. `connect_host` is needed when bot and game server are on different hosts.

## Communication channels

The plugin uses two connections:

1. **Command channel**: the plugin listens on `tcp_port` (10087 by default). The bot connects when it needs a response to a command such as `cx`, `list`, `bc`, or `kick`.
2. **Notification channel**: the plugin connects outward to `bot_ip:bot_port` (10088 by default) to send `register`, `heartbeat`, and `ac` events. Since the plugin initiates this connection, no inbound game-host port mapping is needed for notifications.

Both sides must use the same `AuthToken`. Messages use HMAC authentication, timestamps, and replay checks, but the TCP channel is not encrypted. Use a VPN or firewall allowlists across machines. Empty or legacy-default tokens log a warning and continue for compatibility.

## In-game `.ac` help alert

Press `~` to open the game console and enter `.ac <message>`. The plugin sends the player name, SteamID, and server name to the bot, which forwards the report to the configured QQ group. Online in-game administrators also see a prominent ten-second alert.

## Game-administrator plugin support

The plugin is the executing side of the panel's **game administrators** feature: the panel sends read/write requests over the command channel, and the plugin parses the server's `config_remoteadmin.txt`, writes it, and hot-applies the result at runtime.

- **Protocol**: a length-prefixed `QGA1` frame is layered on top of the existing `v2|` envelope (the frame body is still that envelope), capped at 2 MiB per frame so it can carry a configuration file of several hundred kilobytes. Both formats coexist on the same port, so older clients are unaffected. Fields, operations, and error codes are documented in the [communication protocol reference](../../zh-CN/reference/communication-protocol.md).
- **Capability probe**: the panel first sends the legacy text command `game-admin-capabilities`. A plugin that replies `QGA1` supports the feature; **a plugin that predates it replies with something else, and the panel then asks the operator to upgrade the plugin** instead of failing silently.
- The `Framework` field in LabAPI replies contains `LabAPI`.
- **Write safety**: every participating file is recorded in a durable transaction journal before any file is replaced, and an interrupted write is rolled back on the next start instead of leaving a half-written permission file.
- Install the matching Harmony dependency as described above.

## Dedicated Server placeholder filtering

Some server/plugin combinations add a `Dedicated Server` placeholder entry. The plugin removes it from `cx` counts and `list` replies so panel views, bot responses, and sampled history contain actual players.

See the [LabAPI plugin details](../components/labapi-plugin.md) and [communication protocol reference](../../zh-CN/reference/communication-protocol.md).
