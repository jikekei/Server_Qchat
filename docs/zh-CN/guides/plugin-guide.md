<div align="center">

<img src="../../../assets/readme/doc-guides.svg" width="100%" alt="Server_Qcha 文档：使用与运维指南。">

</div>

[文档中心](../../../docs/README.zh-CN.md) · [项目主页](../../../docs/zh-CN/README.md) · [English](../../en/guides/plugin-guide.md)

# LabAPI 游戏服务端插件指南

> 自 v2.4.4-beta.3 起，项目仅支持 LabAPI，停止维护和发布 EXILED 插件。旧版用户请参阅[迁移说明](../components/exiled-to-labapi-migration.md)。

---

## 目录
- [插件平台与选型](#插件平台与选型)
- [LabAPI 插件安装与配置](#labapi-插件安装与配置)
  - [安装步骤](#安装步骤)
  - [配置说明](#配置说明)
- [核心机制与通信协议](#核心机制与通信协议)
  - [双向通信架构](#双向通信架构)
  - [AuthToken 安全鉴权](#authtoken-安全鉴权)
  - [游戏内 .ac 一键求助与广播](#游戏内-ac-一键求助与广播)
  - [Dedicated Server 自动过滤](#dedicated-server-自动过滤)
  - [游戏管理员权限支持（QGA1）](#游戏管理员权限支持qga1)

---

## 插件平台与选型

从 [发布页](https://github.com/jikekei/Server_Qchat/releases/tag/v2.4.4-beta.4) 下载与游戏版本匹配的 LabAPI 插件包。迁移前先移除旧版 EXILED 插件，同一端口只加载一个版本。

| 游戏版本 | 插件包 | 依赖 DLL 存放目录 |
|---|---|---|
| SCP:SL 15.0 Public Beta | `Server_Qcha-LabAPI-scpsl-15-public-beta-27216658.zip` | `LabAPI/dependencies/<端口>/` |
| 旧版 SCP:SL（LabAPI 1.1.7） | `Server_Qcha-LabAPI-v2.4.0.zip` | `LabAPI/plugins/<端口>/dependencies/` |

## LabAPI 插件安装与配置

### 安装步骤

1. 解压插件包，将 `Server_Qcha.dll` 放入 `LabAPI/plugins/<端口>/`。Windows 下的 `LabAPI` 目录位于 `%APPDATA%/SCP Secret Laboratory/`。
2. 将同一包内 `dependencies/` 中的 DLL 放入上表对应目录，包括管理员配置热应用所需的 `0Harmony.dll`。
3. 启动一次服务器，LabAPI 会生成 `LabAPI/configs/<端口>/Server_Qcha/config.yml`。

### 配置说明
打开生成的插件配置文件，根据实际情况配置以下关键字段：

| 配置项 | 默认值 | 说明 |
|---|---|---|
| `is_enabled` | `true` | 是否启用本插件 |
| `tcp_port` | `10087` | 插件监听的 TCP 命令端口（多服时各服需不同） |
| `ip` | `127.0.0.1` | TCP 命令监听地址 |
| `server_name` | `1服` | 服务器展示名称（会显示在面板与 QQ 回显中） |
| `bot_ip` | `127.0.0.1` | `Server_Qcha.Bot` 所在服务器 IP |
| `bot_port` | `10088` | `Server_Qcha.Bot` 的通知接收端口 |
| `auth_token` | 空 | 安全鉴权密钥，**请自行设置并与主程序一致**。留空或仍使用默认密钥 `QchaSecret_123` 时插件会在启动日志中输出安全警告，但仍继续运行 |

在 `config.yml` 中配置通信参数。

```yaml
tcp_port: 10087
ip: 127.0.0.1
server_name: 1服
bot_ip: 127.0.0.1
bot_port: 10088
auth_token: YourSecretTokenHere
debug: false
```

### 玩家统计与数据库封禁

在面板「数据库」配置 MySQL 连接，首次部署可用「初始化数据库表」创建 `PlayerData` 和 `BanPlayerData`。已有幻梦银河数据库可直接使用原表。

在 LabAPI 的 Server_Qcha 配置中添加 `database_connection_string`，指向面板使用的同一个库。

```yaml
database_connection_string: "Server=127.0.0.1;Port=3306;Database=hmyh;User ID=qcha_game;Password=YOUR_PASSWORD;"
database_player_stats_enabled: true
```

- 配置留空时关闭插件的数据库功能。启用后为插件账号授予 `PlayerData` 的 `SELECT`、`INSERT`、`UPDATE` 和 `BanPlayerData` 的 `SELECT`。按上表部署同包依赖。
- 玩家姓名、时长、击杀与阵亡写入 `PlayerData`，多服增量累加。启用「请勿追踪」的玩家不记录统计。如果同台服已由幻梦银河插件写入同一份统计，可设置 `database_player_stats_enabled: false`，单独保留数据库封禁检查。
- 面板的数据库封禁按完整账号 ID 匹配，例如 `76561198000000000@steam`。插件在玩家加入及在线时检查有效封禁，通常在 5 秒内踢出命中的玩家。面板删除或结束封禁后，玩家可以重新加入。游戏原生封禁继续通过游戏原生方式管理。

---

## 核心机制与通信协议

### 双向通信架构
插件与主程序之间采用两组独立的连接：
1. **命令通道（下行）**：
   - 插件在游戏服监听 `tcp_port`（默认 10087）；
   - 主程序作为客户端按需连入下发指令（如 `cx`、`list`、`bc`、`kick` 等），执行完毕返回结果。
2. **通知通道（上行）**：
   - 插件主动外连主程序的 `bot_ip:bot_port`（默认 10088）；
   - 用于上报服务器注册 (`register`)、周期心跳 (`heartbeat`) 与玩家求助 (`ac`)。
   - **NAT 友好**：由于是由插件主动向外连出，游戏服无需放开入站映射即可完成实时通知推送。

### AuthToken 安全鉴权
所有 TCP 通信报文均强制要求附带 `AuthToken`：
- 主程序下发指令时需携带 Token，插件校验通过后才执行控制台命令；
- 插件上报 `.ac` 消息时携带 Token，主程序校验通过后才转发至 QQ 群；
- 若两端配置的 Token 不匹配，通信将被立即拒绝，杜绝未授权访问与恶意伪造。

### 游戏内 .ac 一键求助与广播
- **触发方式**：玩家在游戏内按 `~` 打开客户端控制台，输入：
  ```text
  .ac <反馈或求助内容>
  ```
- **联动效果**：
  1. 插件立即向主程序推送带有玩家昵称、SteamID、所在服名的结构化消息，由主程序转发至目标 QQ 管理群；
  2. 当前对局内所有拥有管理权限的在线管理员，屏幕正中央同步显示 10 秒醒目广播提示，便于第一时间处理违规行为。

### Dedicated Server 自动过滤
在 SCPSL 某些版本与插件环境下，服务端控制台会生成 `Dedicated Server` 占位玩家。
本插件在执行在线查询 (`cx`)、返回玩家列表 (`list`) 时，已在底层源码中统一过滤掉 `Dedicated Server`，确保 Web 面板、机器人回显及历史采样数据 100% 为真实玩家。

### 游戏管理员权限支持（QGA1）
插件是「游戏管理员」功能的执行端：面板通过命令通道下发读写请求，插件负责解析游戏服的 `config_remoteadmin.txt`、落盘，并在运行时热应用。

- **协议**：在旧 `v2|` 封套之外增加一层带长度前缀的 `QGA1` 帧（**帧正文仍是同一个封套**），单帧上限 2 MiB，用于承载数百 KB 的配置文件；两种格式在同一端口并存，老客户端不受影响。字段、操作与错误码见[通信协议文档](../reference/communication-protocol.md)。
- **能力探测**：面板先发旧文本命令 `game-admin-capabilities`；返回 `QGA1` 表示支持。**未升级的旧插件会返回其它内容，面板据此提示升级插件**，而不是静默失败。
- **框架标识**：LabAPI 插件在响应的 `Framework` 字段中返回 `LabAPI`。
- **写入安全**：所有参与文件在替换前先写持久化事务日志，中途异常可在下次启动自动回滚，不会留下半写的权限配置。
- **LabAPI 依赖**：按[安装步骤](#安装步骤)部署同一插件包中的 `0Harmony.dll`。
