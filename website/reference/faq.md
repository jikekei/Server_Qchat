# 常见问题与排错手册（FAQ）

## Web 面板与账号登录

### Q1：本机 `127.0.0.1:8080` 能打开，但手机或外网电脑无法访问面板？
1. **检查监听绑定地址**：`WebPanel:Host` 默认为 `"127.0.0.1"`（仅限本机回环）。如需外部访问，请在 `appsettings.Local.json` 中改为 `"0.0.0.0"`（或使用 Nginx / Caddy 反向代理）并重启 Bot；
2. **检查云安全组与系统防火墙**：确保云服务器安全组入站规则及 Windows Defender 防火墙 / Linux `ufw` 已放行 `TCP 8080`。

### Q2：初始管理员密码忘记了怎么办？
1. 停止 `Server_Qcha.Bot`（独立守护模式下停止 Bot 不会影响运行中的游戏服）；
2. 在 `appsettings.Local.json` 中临时将 `WebPanel:ResetBuiltInPasswordOnStartup` 设为 `true`；
3. 启动 Bot，使用控制台打印的新随机密码登录并在「账号管理」中修改密码；
4. **将 `ResetBuiltInPasswordOnStartup` 改回 `false`**，避免后续重启再次重置。

### Q3：多个管理员或电脑+手机同时登录会互相顶号吗？
**不会。** 各设备会话通过独立令牌隔离，支持多端同时在线；仅当执行「修改密码」时才会吊销该账号在其他设备上的旧会话。

## 守护进程、进程托管与 SteamCMD 更新

### Q4：使用 Qridge 后还需要运行官方 `LocalAdmin.exe` 吗？
**不需要，也不要对同一实例同时运行。** `Server_Qcha.Daemon` 已完整实现原生 `-console`、`-id`、`-heartbeat` 通信协议，直接将实例的 `ExecutablePath` 指向 `SCPSL.exe` 或 `SCPSL.x86_64` 即可。

### Q5：游戏服崩溃后，为什么自动重启 4 次就停止自愈了？
这是触发了**滑动时间窗口防崩溃死循环熔断**（默认 `480 秒` 内最多连续重启 `4 次`）。当配置文件语法损坏或第三方插件致命报错导致“启动即崩”时，熔断可防止耗尽 CPU 与磁盘空间。请查阅 `localadmin-logs/` 修复报错后在面板手动点击「启动」。

### Q6：为什么在线人数统计没有把 `Dedicated Server` 算进去？
系统已在插件层与趋势采样器中自动剔除 `Dedicated Server` 虚拟占位实体，确保 KPI 看板、24h 折线图和群内 `cx` 查询 100% 反映真实玩家。

### Q7：SteamCMD 在线更新失败或切换后自动回退到了旧版本？
- **检查磁盘空间**：暂存目录 `.qcha-staging` 与回滚备份共需约 **2～3 倍**服务端体积的剩余空间；
- **健康检查自动回滚**：切换新版后若在 `UpdateHealthCheckSeconds`（默认 `180 秒`）内进程退出或无主线程心跳，系统会自动回滚至上一可用版本。

## 服务端插件与通信鉴权

### Q8：面板或机器人执行指令提示 `Unauthorized` 或连接超时？
1. 核对 `appsettings.Local.json` 的 `SocketServer:AuthToken` 与插件 `config.yml` 的 `auth_token` 是否**逐字一致**（区分大小写）；
2. 跨机部署时确认两台机器系统时钟已开启 NTP 同步（`v2` HMAC 防重放要求时间差不超过 `±120 秒`）；
3. 核对插件 `tcp_port` 是否已加入 `SocketServer:Ports`，跨机时防火墙放行该端口并配置可达的 `connect_host`。

### Q9：游戏内输入 `.ac <内容>` 后 QQ 群没收到通知？
1. 检查目标群配置：NapCat 模式核对 `Bot:AcTargetGroupId`，官方模式核对 `OfficialQq:AcTargetGroupOpenId`；
2. 检查插件 `config.yml` 的 `bot_ip` 与 `bot_port`（默认 `10088`）是否指向 Bot 主机，跨机时确保 Bot 端 `NotificationHost` 为 `"0.0.0.0"` 且放行 `TCP 10088` 入站。

### Q10：打开面板「游戏管理员」提示需升级插件或保存失败？
请确认已安装新版 LabAPI 插件，且已将插件包 `dependencies/` 内的 **`0Harmony.dll`** 放入对应版本的依赖目录（15.0 测试服为 `LabAPI/dependencies/<端口>/`，稳定版为 `LabAPI/plugins/<端口>/dependencies/`）。

## QQ 机器人联动

### Q11：群里发送指令机器人完全没反应？
- **腾讯官方机器人（`Official`）**：群聊中必须 **`@机器人 <指令>`** 才会触发（私聊无需 `@`）；沙箱测试期需设 `Sandbox: true` 并将测试群加入开放平台沙箱白名单。
- **NapCatQQ（`NapCat`）**：确认 NapCat 已启用正向 WebSocket 服务端（默认 `6700`），并检查 `Bot:AllowedGroupIds` 白名单是否包含当前群号。可在面板将日志级别热切换为 `Debug` 观察事件上报。
