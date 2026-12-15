# 系统架构与独立守护进程详解

自 `v2.0` 架构重构以来，**Server_Qcha (Qridge)** 的核心设计目标是**彻底取代官方命令行黑框 `LocalAdmin.exe`**，消除“控制台重启导致全服玩家掉线”的单点故障，并为多实例集群提供原生管道监控、静默卡死自愈与自动内存回收。

## 三层解耦组件模型

| 组件层 | 可执行程序 / 产物 | 核心职责 | 重启/升级影响半径 |
| --- | --- | --- | --- |
| **控制与社群中枢** | `Server_Qcha.Bot` | 提供响应式 Web 运维面板、RBAC 鉴权、审计日志、`/api/ops/v1` 运维接口、双引擎 QQ 机器人及 MySQL 定时备份 | 重启或升级时**仅短暂断开网页和 QQ 几秒**，游戏服与在线对局**零影响** |
| **独立常驻守护层** | `Server_Qcha.Daemon` | 担任 `SCPSL` 游戏进程的父进程，维护原生控制台 TCP 管道、心跳状态机、崩溃重启限流、内存超限回收与 SteamCMD 暂存切换 | 常驻低开销运行；`v2.4.4-beta.5+` 进一步分离常驻 **Host** 与可在线热替换的**管理进程** |
| **游戏内桥接插件** | `Server_Qcha.dll` (LabAPI) | 驻留于各 `SCPSL` 实例内，监听下行命令、热应用 `config_remoteadmin.txt`（`QGA1`）、上报心跳与 `.ac` 求助、读写 MySQL 战绩与封禁 | 随单台游戏服运行，单实例异常互不波及 |

```mermaid
graph LR
  Browser["桌面 / 手机浏览器"]
  Bot["Server_Qcha.Bot (Web 面板 & QQ Bot)"]
  Daemon["Server_Qcha.Daemon (独立常驻守护)"]
  Game["SCPSL.exe / SCPSL.x86_64"]

  Browser <-->|"HTTP 8080"| Bot
  Bot <-->|"内部 HTTP 10090 + DaemonToken"| Daemon
  Daemon -->|"原生控制台 TCP 管道 & -id PID"| Game
  Bot -.->|"随时重启或升级面板与机器人"| Safe["守护与游戏服持续运行，在线玩家零掉线"]
```

::: tip v2.4.4-beta.5+ 守护管理进程热切换
在 `v2.4.4-beta.5` 及更高版本中，独立守护架构将持有游戏子进程句柄与控制台管道的**常驻 Host** 与提供内部 HTTP 接口的**管理进程**解耦。执行「热重启管理进程」时，系统先启动候选进程校验版本与 Host 连通性，通过后平滑接管，旧进程保留 15 秒排空请求——无需停服即可升级守护管理逻辑（仅替换底层 Host 本体时需安排维护窗口）。
:::

## 官方 LocalAdmin 原生管道协议接管

为什么使用 Qridge 后**完全不需要再运行官方 `LocalAdmin.exe`**？因为 `Server_Qcha.Daemon` 从底层 100% 实现了官方 LocalAdmin 与 `SCPSL` 游戏引擎之间的原生控制台通信协议：

1. **动态分配专属本地端口**：每启动一个游戏实例，守护进程在本地回环绑定一个独立随机 TCP 端口作为控制台服务端。
2. **标准参数注入**：使用官方原生参数拉起 `SCPSL.exe` / `SCPSL.x86_64`，包含 `-console <port>`、`-id <daemon_pid>`、`-heartbeat <threshold>`、`-port <game_port>` 及附加 `ExtraArguments`。
3. **双向二进制帧编解码**：
   - **上行流**：实时解码游戏主进程输出的带长度前缀帧、控制码与 ANSI 色彩序列，同时写入内存环形缓冲区（默认 `2000` 行）并按日持久化落盘至 `localadmin-logs/`；
   - **下行流**：将面板下发的控制台命令（如 `sr`、`rnr`、`ban`、`reload configs`）封装为标准下行帧安全写入游戏进程。

## 心跳有限状态机（FSM）与静默卡死自愈

当 Unity / Mono 服务端发生死锁或主线程挂起时，进程往往并未退出（PID 仍在），但已无法响应玩家操作。`Server_Qcha.Daemon` 为每个实例维护独立的心跳有限状态机：

```mermaid
stateDiagram-v2
  [*] --> Stopped: 初始未启动
  Stopped --> AwaitingFirstHeartbeat: 启动 SCPSL 进程 (80s 启动宽限期)
  AwaitingFirstHeartbeat --> Active: 收到首个主线程心跳帧 (0x17)
  AwaitingFirstHeartbeat --> CrashRecovery: 宽限期超时或启动即退出
  Active --> Active: 周期收到心跳帧 (间隔 < 30s)
  Active --> HangDetected: 心跳间隔超出阈值 (默认 30s)
  HangDetected --> CrashRecovery: 倒计时 (默认 11s) 后终止挂起进程
  CrashRecovery --> AwaitingFirstHeartbeat: 滑动窗口配额充足，自动重拉起
  CrashRecovery --> CircuitOpen: 480s 内连续崩溃达 4 次，熔断暂停自愈
  CircuitOpen --> AwaitingFirstHeartbeat: 管理员修复故障后手动启动
```

- **启动宽限期（`AwaitingFirstHeartbeat`）**：给予 **80 秒**首包宽限期，避免服务器冷启动加载大型地图和插件时被误判假死。
- **活跃期检测（`Active`）**：持续追踪主线程上报的 `0x17` 心跳信号；超出 `HeartbeatSpanMaxThreshold`（默认 **30 秒**）未收到心跳即判定静默卡死，经过 `HeartbeatRestartInSeconds`（默认 **11 秒**）倒计时后主动终止僵尸进程并重拉起。
- **滑动时间窗口防崩溃死循环**：默认在 `480 秒` 窗口内最多允许连续自动重启 `4 次`；若因配置损坏导致“启动即崩”，配额耗尽后自动熔断暂停自愈，保护宿主机 CPU 与磁盘 I/O。

## 单服智能内存自动回收

针对长时间运行后内存缓慢增长的痛点，系统内置了不打断在线对局的内存回收调度器：

1. **默认阈值**：单服默认 `2048 MiB`（2 GiB），可在面板「编辑配置」中按服调整，显式设为 `0` 关闭。
2. **防抖采样**：进程运行满 **10 分钟**后每 **15 秒**采样一次物理工作集，**连续 3 次超限**才安排回收，杜绝瞬时波峰误判。
3. **回合末无感切换**：
   - **有玩家在线时**：向游戏下发原生 **`rnr`（RestartNextRound）** 指令预约本回合结束后重启，回合结算时游戏原生引导全体客户端重连同一地址；
   - **空服无人时**：直接执行优雅重启释放内存；
   - **更新互斥**：SteamCMD 在线更新期间自动暂停内存回收。

## 运行时数据目录收敛（`data/`）

所有运行期持久化状态均隔离存放在 `data/` 目录，升级时只需保留 `data/` 与 `appsettings.Local.json`：

| 路径 | 用途说明 |
| --- | --- |
| `data/panel.db` | Web 面板 SQLite 数据库（账号、RBAC 权限、会话哈希、审计日志、24h 在线趋势采样） |
| `data/bot-settings.json` | Web 面板在线热切换保存的 QQ 机器人引擎运行态覆盖配置 |
| `data/localadmin-servers.json` | 面板中可视化新增或修改的托管服务器实例列表 |
| `data/localadmin-update-schedules.json` | SteamCMD 每日定时检查与一次性预约更新计划 |
| `data/operations-api.json` | `/api/ops/v1` 运维 API 开关与多令牌元数据（仅保存名称、标识与哈希） |
| `data/mysql-backups/` | MySQL 每日 `03:00` 自动备份与手动导出的 `.sql.gz` 归档文件 |
| `data/tools/` | 自动按需下载缓存的官方 `mysqldump` 客户端可执行文件 |
| `data/system-updates/` | `v2.4.4-beta.5+` 系统更新运行目录与 `plugin-backup/<端口>` 插件升级备份 |
| `localadmin-logs/` | 按 `<实例ID>/<yyyy-MM>/<yyyy-MM-dd>/` 归档的游戏服全量原始控制台日志 |
