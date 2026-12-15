# 配置文件参考字典

本页提供 **Server_Qcha (Qridge)** 主程序与独立守护进程（`appsettings.Local.json`）、LabAPI 服务端插件（`config.yml`）的全部配置项字典及默认端口速查表。

## 配置加载与覆盖优先级

启动时按**从低到高**依次合并（高优先级覆盖同名字段）：
1. `appsettings.json` —— 发行包内置默认值（升级版本会被替换，请勿在此保存密钥）；
2. `appsettings.Local.json` —— **推荐使用的本地私有配置**（已被 `.gitignore` 忽略，升级时保留）；
3. 操作系统环境变量 —— 双下划线 `__` 表示层级（如 `WebPanel__Port=8080`、`MySql__ConnectionString=...`）；
4. `data/` 运行态持久化文件 —— Web 面板在线保存的托管实例（`data/localadmin-servers.json`）与机器人设置（`data/bot-settings.json`）。

## 默认端口与核心目录速查

| 端口 / 目录 | 归属组件 | 默认绑定 | 用途说明 |
| --- | --- | --- | --- |
| `TCP 8080` | `Server_Qcha.Bot` | `127.0.0.1` | Web 运维面板与 `/api/ops/v1` REST 接口 |
| `TCP 10090` | `Server_Qcha.Daemon` | `127.0.0.1` | Bot 与独立守护进程的内部 HTTP 管理端点 |
| `TCP 10087` (+N) | LabAPI 插件 | `127.0.0.1` | 下行命令通道与 `QGA1` 权限帧通道（多服按端口区分） |
| `TCP 10088` | `Server_Qcha.Bot` | `127.0.0.1` | 上行通知通道（接收服务器注册、心跳与 `.ac` 实时求助） |
| `TCP 6700` | NapCatQQ | `127.0.0.1` | NapCat 模式下的 OneBot 11 正向 WebSocket 端口 |
| `data/` | `Server_Qcha.Bot` | 本地目录 | 面板 SQLite 库、运维令牌哈希、MySQL 压缩备份与更新备份 |
| `localadmin-logs/` | `Server_Qcha.Daemon` | 本地目录 | 按 `<实例ID>/<yyyy-MM>/<yyyy-MM-dd>/` 归档的游戏服原始日志 |

## `WebPanel`（Web 运维面板）

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `Enabled` | `bool` | `true` | 是否启动 Web 运维面板与运维 API 服务 |
| `Host` | `string` | `"127.0.0.1"` | 监听网卡地址；外网或局域网访问请设为 `"0.0.0.0"` 并加防火墙/反向代理 |
| `Port` | `int` | `8080` | Web 面板 HTTP 访问端口 |
| `SessionMinutes` | `int` | `480` | 登录会话过期有效时长（分钟） |
| `DatabasePath` | `string` | `"data/panel.db"` | 面板内置 SQLite 数据库路径 |
| `DefaultAdminUsername` | `string` | `"admin"` | 首次初始化创建的超级管理员用户名 |
| `ResetBuiltInPasswordOnStartup` | `bool` | `false` | 忘记密码应急开关：临时设为 `true` 重启可重置随机密码并打印至控制台，恢复后务必改回 `false` |

## `LocalAdmin`（独立守护进程、SteamCMD 更新与日志）

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `Enabled` | `bool` | `true` | 是否启用游戏服进程托管功能 |
| `Mode` | `string` | `"Daemon"` | `"Daemon"` 为独立常驻守护架构（推荐）；`"Embedded"` 为内嵌模式 |
| `DaemonUri` | `string` | `"http://127.0.0.1:10090"` | 独立守护进程内部通信端点 |
| `DaemonToken` | `string` | `""` | Bot 与守护进程鉴权密钥，请自定义 24 位以上高强度随机字符串 |
| `AutoStartDaemon` | `bool` | `true` | Bot 启动时若检测到守护未运行，是否自动在后台静默拉起 |
| `DefaultExecutablePath` | `string` | 平台路径 | 新增服务器实例时的默认 `SCPSL.exe` / `SCPSL.x86_64` 路径 |
| `LabApiDirectory` | `string` | `""` | 自定义 LabAPI 根目录（含 `plugins/`），用于面板自动检测与批量更新插件 |
| `ConsoleBufferLines` | `int` | `2000` | Web 交互控制台内存环形缓冲保留的最大行数 |
| `LogDirectory` | `string` | `"localadmin-logs"` | 游戏服原始输出文件日志归档根目录 |
| `WriteLogFiles` | `bool` | `true` | 是否将控制台采集流实时写入本地日志文件 |
| `LogExpirationDays` | `int` | `0` | 历史归档日志自动清理保留天数（`0` 为永久保留） |
| `SteamCmdPath` | `string` | `""` | SteamCMD 路径；留空自动查找，首次更新若缺失会自动下载 |
| `SteamAppId` | `int` | `996560` | SCP:SL 专用服务器 Steam AppID |
| `UpdateBetaBranch` | `string` | `""` | 全局默认 Steam 更新分支（留空或 `"public"` 为正式分支） |
| `UpdateValidate` | `bool` | `true` | SteamCMD 更新时是否附带 `validate` 校验完整文件 |
| `UpdateTimeoutMinutes` | `int` | `60` | 单次 SteamCMD 运行超时（分钟） |
| `UpdateDefaultMode` | `string` | `"auto"` | 默认切换时机：`"auto"`、`"roundEnd"` 或 `"now"` |
| `UpdatePendingTimeoutMinutes` | `int` | `60` | 暂存完成后等待回合结束的最长分钟数（`0` 表示无限等待） |
| `UpdateApplyWhenIdle` | `bool` | `true` | `auto` 模式下服务器变为空服时立即执行切换 |
| `UpdateHealthCheckSeconds` | `int` | `180` | 切换后启动健康检查秒数，期间退出或无心跳自动回滚旧版 |
| `UpdateBackupRetentionDays` | `int` | `7` | 共享回滚备份与差异备份自动保留天数（`v2.4.4-beta.4+`） |
| `Servers` | `array` | `[]` | 托管服务器实例列表（字段见下表） |

### `LocalAdmin:Servers[*]` 实例字段

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `Id` | `string` | `"main"` | 实例唯一标识（仅允许英文字母、数字、`_`、`-`） |
| `Name` | `string` | `"主服务器"` | Web 面板展示名称 |
| `ExecutablePath` | `string` | 必填 | 服务端可执行文件路径（仅允许文件名 `SCPSL.exe` 或 `SCPSL.x86_64`） |
| `WorkingDirectory` | `string` | `""` | 运行工作目录，留空自动取程序所在目录 |
| `GamePort` | `int` | `7777` | 游戏联机端口 |
| `ExtraArguments` | `string` | `""` | 传递给 SCPSL 的附加启动参数 |
| `InstallDirectory` | `string` | `""` | SteamCMD 更新根目录，留空取可执行文件所在目录 |
| `BetaBranch` | `string` | `""` | 单实例覆盖的 Steam 分支名，留空沿用全局 `UpdateBetaBranch` |
| `AutoStart` | `bool` | `false` | 守护进程启动时是否自动拉起本实例 |
| `EnableHeartbeat` | `bool` | `true` | 是否启用主线程心跳监控与静默卡死自愈 |
| `HeartbeatSpanMaxThreshold` | `int` | `30` | 心跳失联判定阈值（秒） |
| `HeartbeatRestartInSeconds` | `int` | `11` | 判定假死后触发重启的倒计时（秒） |
| `RestartOnCrash` | `bool` | `true` | 异常崩溃退出时是否自动重新拉起 |
| `RestartLimit` | `int` | `4` | 滑动窗口内允许的最大连续自动重启次数 |
| `RestartTimeWindowSeconds` | `int` | `480` | 崩溃重启限流的滑动时间窗口长度（秒） |
| `GracefulStopTimeoutSeconds` | `int` | `30` | 优雅关服等待超时（秒） |
| `DisableAnsiColors` | `bool` | `true` | 是否移除原始 ANSI 终端控制符 |
| `RedirectStandardStreams` | `bool` | `true` | 是否重定向采集标准输出与标准错误流 |

## `Bot`、`OfficialQq` 与 `GoCqHttp`

| 配置路径 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `Bot:Mode` | `string` | `"NapCat"` | 运行模式：`"NapCat"`、`"Official"`、`"Both"` 或 `"None"` |
| `Bot:AllowedGroupIds` | `long[]` | `[]` | NapCat 允许响应普通指令的 QQ 群白名单（空数组为全部群） |
| `Bot:AdminUserIds` | `long[]` | `[]` | NapCat 管理指令 QQ 号严格白名单（强烈建议显式配置） |
| `Bot:NotifyGroupIds` | `long[]` | `[]` | 接收日常系统通知的 QQ 群列表 |
| `Bot:NotifyPrivateUserIds` | `long[]` | `[]` | 接收日常通知及允许私聊的 QQ 号列表 |
| `Bot:AcTargetGroupId` | `long` | `0` | NapCat 接收游戏内 `.ac` 报警的目标管理群号 |
| `GoCqHttp:WsBaseUri` | `string` | `"ws://127.0.0.1:6700"` | OneBot 11 正向 WebSocket 服务端地址 |
| `GoCqHttp:ReconnectDelaySeconds` | `int` | `5` | 断线初始重连等待秒数（最大退避 `MaxReconnectDelaySeconds` 默认 `30`） |
| `OfficialQq:ApiBase` | `string` | `"https://api.bot.qq.com"` | 腾讯官方机器人 OpenAPI v2 基地址 |
| `OfficialQq:AppId` | `string` | `""` | 开放平台分配的机器人 AppID |
| `OfficialQq:ClientSecret` | `string` | `""` | 开放平台分配的 AppSecret / ClientSecret |
| `OfficialQq:Sandbox` | `bool` | `false` | 是否连接沙箱测试环境 |
| `OfficialQq:Intents` | `int` | `33554432` | 官方 WebSocket 事件订阅位掩码 |
| `OfficialQq:MaxTextLength` | `int` | `800` | 单条回复最大字符数，超出自动分段发送 |
| `OfficialQq:AllowActivePush` | `bool` | `false` | 是否启用主动消息推送（需平台开通对应权限） |
| `OfficialQq:AdminOpenIds` | `string[]` | `[]` | 官方模式管理指令 `UserOpenId` 严格白名单 |
| `OfficialQq:AllowedGroupOpenIds` | `string[]` | `[]` | 官方模式允许响应的群组 `GroupOpenId` 白名单 |
| `OfficialQq:AcTargetGroupOpenId` | `string` | `""` | 官方模式接收 `.ac` 报警的目标群 `GroupOpenId` |

## `SocketServer`、`MySql` 与 LabAPI `config.yml`

| 配置位置与字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `SocketServer:Host` | `string` | `"127.0.0.1"` | 游戏服插件默认主机 IP |
| `SocketServer:Ports` | `int[]` | `[ 10087 ]` | 各游戏服插件监听的命令端口列表 |
| `SocketServer:NotificationHost` | `string` | `"127.0.0.1"` | 接收插件注册、心跳与 `.ac` 上报的绑定 IP |
| `SocketServer:NotificationPort` | `int` | `10088` | 通知接收端口 |
| `SocketServer:AuthToken` | `string` | `""` | 双向 HMAC-SHA256 鉴权密钥，必须与所有插件 `auth_token` 完全一致 |
| `MySql:ConnectionString` | `string` | `""` | MySQL 数据库连接字符串 |
| `MySqlBackup:Enabled` | `bool` | `true` | 是否开启每日 `03:00` 自动 `.sql.gz` 备份 |
| `MySqlBackup:DumpExecutable` | `string` | `""` | 自定义 `mysqldump` 路径；留空自动查找或下载至 `data/tools/` |
| `config.yml -> tcp_port` | `int` | `10087` | 本实例插件监听的 TCP 命令端口（占用时自动 `+1` 探测） |
| `config.yml -> ip` | `string` | `"127.0.0.1"` | 本实例插件命令通道绑定 IP |
| `config.yml -> server_name` | `string` | `"1服"` | 面板与 QQ 回显展示名称 |
| `config.yml -> bot_ip` / `bot_port` | `string` / `int` | `"127.0.0.1"` / `10088` | `Server_Qcha.Bot` 的通知监听地址与端口 |
| `config.yml -> auth_token` | `string` | `""` | 与 Bot 端 `SocketServer:AuthToken` 一致的通信密钥 |
| `config.yml -> connect_host` | `string` | `""` | 跨机部署时告知 Bot 回连本服使用的可达 IP（同机留空） |
| `config.yml -> database_connection_string` | `string` | `""` | 指向与面板同一个 MySQL 库以开启玩家统计和数据库封禁 |
| `config.yml -> database_player_stats_enabled` | `bool` | `true` | 是否增量写入 `PlayerData` 玩家战绩（`false` 可仅保留封禁检查） |
