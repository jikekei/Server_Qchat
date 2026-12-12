<div align="center">

<img src="../../../assets/readme/doc-releases.svg" width="100%" alt="Server_Qcha 文档：更新日志与发布。">

</div>

[文档中心](../../../docs/README.zh-CN.md) · [项目主页](../../../docs/zh-CN/README.md)

# 更新日志 (Changelog)

## 2.4.4-beta.4（预发布）- 2026-12-13

- SteamCMD 更新窗口自动获取分支列表，受保护分支提示输入密码。自动检查和预约更新支持指定分支。
- 同一构建的相同文件共享一份备份，保留各服差异。备份默认保留 7 天，到期自动删除。

[2.4.4-beta.4 发布说明](v2.4.4-beta.4.md)

## 2.4.4-beta.1（预发布）- 2026-11-21

- SteamCMD 支持所有实例在线时暂存新版本，选中实例按切换时机重启，其余实例继续运行。
- 面板统一提供单服、批量、自动检查和预约更新。自动检查支持提醒或自动更新。

[2.4.4-beta.1 发布说明](v2.4.4-beta.1.md)

## 2.4.3 - 2026-11-20

- Web 面板新增 MySQL 自动备份和手动备份，支持首次备份时自动配置工具。
- QQ 机器人的 `/cx` 和 `/info` 隐藏空服，全服在线但无人时显示暖服提示。

[2.4.3 发布说明](v2.4.3.md)

## 2.4.2 - 2026-11-19

- 运维 API 支持执行 QQ 机器人指令并返回完整回复。
- Web 面板支持创建和单独撤销多个命名令牌，旧令牌继续有效。

[2.4.2 发布说明](v2.4.2.md)

## 2.4.1 - 2026-11-18

- 守护进程加载 `appsettings.Local.json`，保留环境变量、命令行参数和面板保存实例的优先级。
- Windows 启动提示引导查看 Bot 日志里实际监听的地址和端口。

[2.4.1 发布说明](v2.4.1.md)

## 2.4.0 - 2026-11-17

- LabAPI 和 EXILED 插件接入面板 MySQL，支持玩家统计累加和按账号 ID 执行数据库封禁。
- 面板按数据库时间保存和判断封禁期限，玩家统计与 QQ 绑定使用同一张 `PlayerData` 表。

[2.4.0 发布说明](v2.4.0.md)

## 2.3.0 - 2026-11-17

- 新增 SteamCMD 暂存更新与回滚、运维 API 和归档日志。
- 优化控制台实时刷新、历史日志浏览与指令防重复提交。
- 新增单服内存回收，默认阈值 2 GiB。Windows 和 Linux 自包含包统一将 DLL 放入 `runtime/`。

[2.3.0 发布说明](v2.3.0.md)

## 2.2.0 - 2026-09-30

### 新功能
- Web 面板新增游戏管理员管理：按服务器读取和管理管理员、权限组及预设，支持离线 UserID、逐项原生权限、个人覆盖和恢复跟随权限组。
- 插件权限支持总开关与允许 / 拒绝节点；支持权限组跨服复制、配置版本冲突检测、持久化回滚及审计记录。新模块需要 `game-admin.manage` 权限。
- EXILED 与 LabAPI 插件增加结构化权限命令；旧文本命令保留兼容，旧插件通过能力查询提示升级。

### 修复
- 插件 TCP 请求使用独立超时并关闭连接，不再依赖 Mono 对异步读取取消令牌的支持；读取限时 2 秒，响应写入限时 15 秒。
- 每个插件监听器最多接纳 32 个并发连接；入站帧限制 300 KiB，长度校验后才分配正文内存。响应上限保留 2 MiB，面板请求按 UTF-8 字节限制 256 KiB。
- 修复插件心跳失败重试计数溢出。

### 界面
- 主页资源模块改为紧凑三列表格，只显示指标、压力指数与状态；保留综合负载、平滑值、60 秒峰值、运行建议和采集明细。
- 适配手机与深浅色主题；未采集的数据显示占位，避免误报零负载。

### 升级与验证
- Bot、守护进程、共享运行时及两套插件版本统一为 2.2.0；建议同步升级 Bot 和对应游戏服插件。
- 发布包不包含运行数据或本机配置。升级只替换程序文件，保留现有 `data/`、`appsettings*.json`、日志及游戏服配置。更新守护进程前安排维护窗口，其退出会停止托管游戏服。
- LabAPI 必须同时部署 `dependencies/0Harmony.dll`；不包含游戏程序集。
- Bot 构建和自动化测试、两套插件编译及针对两套监听器的 TCP 回归测试在发布前执行；真实 SCP:SL / Mono 联调与游戏服重启持久化验证尚未完成。

## v2.0.0 — 2026-09-21

### 架构级重大升级与新特性

#### 1. 独立常驻守护进程架构 (Server_Qcha.Daemon)
- **进程生命周期彻底解耦**：将 SCPSL 游戏服务端的父进程托管职责剥离为独立的轻量常驻守护进程 `Server_Qcha.Daemon.exe`。
- **零宕机平滑运维**：Web 面板或 QQ 机器人因更新、配置修改、重启或意外异常退出时，**底层守护进程与游戏服务端持续平稳运行，在线玩家零感知、不掉线！**
- **自拉起与互联机制**：Bot 默认通过 `AutoStartDaemon: true` 自动探测并拉起守护进程，两者通过本地带密钥鉴权的轻量 HTTP API 进行毫秒级内部通信。

#### 2. Web 管理面板增加守护进程监控与生命周期控制
- **实时性能看板卡片**：在「服务器进程」页面顶部集成守护进程核心指标卡片，实时呈现运行状态指示灯、PID、物理工作集内存 (MB)、专用内存 (MB)、进程运行时长 (天/时/分/秒)、并发线程数以及托管游戏服数量。
- **生命周期一键控制**：提供守护进程的启动、平滑停止、重启与手动刷新状态功能，支持带二次确认的安全关机防护。

#### 3. QQ 官方机器人开放平台 (OpenAPI v2) 原生集成
- **官方合规协议接入**：完整对接腾讯 QQ 开放平台 OpenAPI v2，基于 WebSocket 长连接保活与 AccessToken 动态刷新。
- **多端消息收发与分段**：支持群聊（需 @机器人）与私聊指令交互，内置被动回复配额管理（`msg_seq`）与长文本自动智能分段下发。
- **官方输入面板 (/v2/panels) 自动化管理**：自动根据系统指令集生成符合腾讯规范的输入面板结构，管理员敏感指令自动附带 `only_admin: true` 权限控制，并支持在 Web 面板上一键同步或清空。

#### 4. 双接入引擎在线平滑热切换
- 支持在 NapCat (OneBot 11) 与 QQ 官方机器人之间在线切换，自动断开旧连接并启动新协议引擎，无需重启主程序。

#### 5. 运行时数据目录集中收敛
- 引入统一的数据目录隔离机制，所有本地运行时生成的持久化文件统一收敛至 `data/` 目录（包含 `panel.db*`、`bot-settings.json`、`localadmin-servers.json` 等），便于多环境迁移与一键备份。

#### 6. 进程保护与启动脚本体系
- **单实例互斥保护**：引入 `Local\Server_Qcha_Bot_SingleInstance` 系统互斥体，防止误双击导致端口冲突。
- **异常退出控制台暂停**：主程序启动或运行发生未捕获异常时自动 pause 停顿，彻底杜绝黑框闪退导致无法排查错误的问题。
- **开箱即用运维脚本**：配套提供 `一键启动(守护+机器人).bat`、`启动守护进程(Daemon).bat` 与 `停止守护进程.bat`。

---

## v1.2.0 — 2026-05-21

### 新功能

#### 1. 游戏内 `.ac` 实时推送指令
玩家可在游戏中按 `~` 打开控制台，输入 `.ac <消息内容>`，消息将实时推送至指定 QQ 群。
- **主动推送架构**：游戏服务端在指令触发时，异步建立 TCP 连接将消息发往 QQ 机器人，发送完毕立即断开。全程在后台线程执行，不阻塞游戏主线程。
- **管理员同步广播**：当玩家使用 `.ac` 发送消息后，当前对局内所有拥有管理权限（`RemoteAdminAccess`）的在线管理员屏幕上会同时显示持续 10 秒的广播提示。
- **目标群聊统一配置**：推送目标 QQ 群号在机器人端配置文件中管理。

#### 2. 双向通信鉴权系统 (AuthToken)
为游戏服务端插件与 QQ 机器人之间的所有 TCP 通信增加了安全校验层。
- 双端通过设置相同的 `AuthToken` 进行身份认证，所有通信数据自动附带 Token 签名。
- 双向强制校验，防止第三方伪造控制指令或垃圾推送。
- `AuthToken` 留空时自动回退为无鉴权兼容模式。

#### 3. 后台通知监听服务
QQ 机器人端新增独立的 TCP 监听服务，专门用于接收游戏服务端的主动推送。
- 支持自定义监听 IP（`NotificationHost`）和端口（`NotificationPort`）。
- 与命令通信端口完全独立，互不干扰。

### 配置说明

#### 游戏服务端插件配置（EXILED `config.yml`）
```yaml
server_qcha:
  bot_i_p: '127.0.0.1'
  bot_port: 10088
  auth_token: 'YourSecretTokenHere'
```

#### QQ 机器人端配置（`appsettings.json`）
```json
{
  "SocketServer": {
    "Host": "127.0.0.1",
    "Ports": [ 10087 ],
    "NotificationHost": "127.0.0.1",
    "NotificationPort": 10088,
    "AuthToken": "YourSecretTokenHere",
    "ConnectTimeoutMs": 10000,
    "ReadTimeoutMs": 2000,
    "Retries": 3,
    "RetryDelayMs": 1000
  },
  "Bot": {
    "AllowedGroupIds": [],
    "NotifyGroupIds": [],
    "NotifyPrivateUserIds": [],
    "AcTargetGroupId": 123456789
  }
}
```

### 涉及文件变更

#### 游戏服务端插件（server/）
- `Main.cs`：新增 `BotIP`、`BotPort`、`AuthToken` 配置项；添加 `Instance` 单例。
- `TcpCommandServer.cs`：接入 AuthToken 鉴权逻辑。
- `AcCommand.cs`：实现 `.ac` 控制台指令。
- `BotNotificationClient.cs`：异步 TCP 推送客户端。
- `Server_Qcha.csproj`：引入新增编译文件。

#### QQ 机器人端（bot/）
- `Configuration/BotOptions.cs`：新增 `AcTargetGroupId`。
- `Configuration/SocketServerOptions.cs`：新增 `NotificationHost`、`NotificationPort`、`AuthToken`。
- `Socket/SocketCommandClient.cs`：发送命令时附带 AuthToken。
- `Socket/BotNotificationListenerService.cs`：后台 TCP 通知监听服务。
- `Program.cs`：注册 `BotNotificationListenerService`。
- `appsettings.json` / `appsettings.Example.json`：新增配置字段。

### 安全须知
部署前请务必修改默认的 `AuthToken`。检测到仍在使用默认值 `QchaSecret_123`（或留空）时，启动日志会输出安全警告，程序仍继续启动；游戏服端与机器人端的 Token 必须完全一致。

---

## v1.0.0 — 2026-05-20
- 基础 OneBot 11 / NapCat 接入与 SCPSL 游戏服 TCP 命令交互。
- 基础指令集：`/help`、`/cx`、`/info`、`/list`、`/bd`、`/me`、`/version`、`/bc`、`/round`、`/ban`、`/setadmin`。
