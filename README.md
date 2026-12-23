<div align="center">

<img src="assets/readme/hero-en.svg" width="100%" alt="Server_Qcha — SCP:SL server operations in the browser">

# Server_Qcha (Qridge)

**Manage SCP: Secret Laboratory servers from a browser and route player requests to QQ.**

**[Web Wiki](https://jikekei.github.io/Server_Qchat/en/)** · [Quick start](https://jikekei.github.io/Server_Qchat/en/guide/quick-start) · [简体中文](https://jikekei.github.io/Server_Qchat/) · [Releases](https://github.com/jikekei/Server_Qchat/releases)

[![Release including pre-releases](https://img.shields.io/github/v/release/jikekei/Server_Qchat?include_prereleases&style=flat-square&color=2563EB)](https://github.com/jikekei/Server_Qchat/releases)
[![CI](https://img.shields.io/github/actions/workflow/status/jikekei/Server_Qchat/ci.yml?style=flat-square&label=CI)](https://github.com/jikekei/Server_Qchat/actions/workflows/ci.yml)
[![LabAPI](https://img.shields.io/badge/Plugin-LabAPI-0D9488?style=flat-square)](https://jikekei.github.io/Server_Qchat/en/guide/labapi-mysql)
[![License: Apache 2.0](https://img.shields.io/badge/License-Apache%202.0-16A34A?style=flat-square)](LICENSE)

</div>

Qridge gives your team one console for multiple SCP:SL servers. A standalone daemon supervises the game processes, so you can restart the web panel and its built-in QQ bot while players finish their round.

[![Qridge web operations panel in English](assets/readme/fwqylt-en.png)](https://jikekei.github.io/Server_Qchat/en/guide/web-panel)

## What you can do

- **Run multiple servers.** Follow live logs, track player counts and memory usage, and let the daemon recover crashed processes.
- **Update between rounds.** Stage SteamCMD builds while players are online, deploy at round end and roll back if a new build fails to start.
- **Manage your team.** Assign panel roles, review operator actions and apply in-game permissions through LabAPI.
- **Handle player reports.** Forward in-game `.ac` requests to a staff group through Tencent QQ Bot or NapCat.

## Web Wiki

**[Start here for Windows or Linux](https://jikekei.github.io/Server_Qchat/en/guide/quick-start)** · [English Wiki](https://jikekei.github.io/Server_Qchat/en/) · [中文 Wiki](https://jikekei.github.io/Server_Qchat/)

| I want to… | Guide |
| --- | --- |
| Supervise servers and schedule game updates | [Web panel and daemon](https://jikekei.github.io/Server_Qchat/en/guide/web-panel) |
| Connect a QQ group and set up staff alerts | [QQ bot integration](https://jikekei.github.io/Server_Qchat/en/guide/qq-bot) |
| Choose a plugin build or sync bans across servers | [LabAPI and MySQL](https://jikekei.github.io/Server_Qchat/en/guide/labapi-mysql) |
| Query player counts without a game plugin | [Lightweight API bot](https://jikekei.github.io/Server_Qchat/en/guide/lightweight-api) |
| Look up ports, paths and settings | [Configuration reference](https://jikekei.github.io/Server_Qchat/en/reference/configuration) |
| Diagnose startup or connection problems | [FAQ and troubleshooting](https://jikekei.github.io/Server_Qchat/en/reference/faq) |
| Secure a deployment or build from source | [Security and build guide](https://jikekei.github.io/Server_Qchat/en/reference/security) |

## Contributing

[Report a bug or request a feature](https://github.com/jikekei/Server_Qchat/issues) · [Submit a pull request](https://github.com/jikekei/Server_Qchat/compare)

For bug reports, include your Qridge version, OS, game build and steps to reproduce. Remove credentials from logs and report vulnerabilities privately.

## License

Qridge is licensed under the [Apache License 2.0](LICENSE). SCP: Secret Laboratory, Unity and LabAPI are subject to their respective terms.
