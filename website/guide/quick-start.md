# 快速上手与全平台部署

本页引导您在 **5 分钟**内完成 **Server_Qcha (Qridge)** 的首次安装、独立守护进程托管配置、LabAPI 服务端插件对接与连通性自检。

::: tip 仅需无插件群内查人数？
如果您不需要 Web 面板、进程守护与游戏内管理能力，只想在 QQ 群里零插件查询服务器在线人数，可直接前往 [轻量无插件查服版 (`Server_Qchat_API`)](/guide/lightweight-api)。
:::

## 运行环境要求

| 组件 | 推荐环境 | 说明 |
| --- | --- | --- |
| **操作系统** | Windows 10 / 11 / Windows Server 2016+ 或 Linux x64 | 官方发布包为**自包含（Self-Contained）ZIP**，内置 `.NET 8` 运行时，开箱即用 |
| **游戏服务端** | SCP: Secret Laboratory Dedicated Server | 通过 SteamCMD（AppID `996560`）安装；支持常规稳定版与 `15.0 Public Beta` |
| **插件框架** | **LabAPI**（Northwood 官方插件框架） | 自 `v2.4.4-beta.3` 起仅维护 LabAPI 插件；迁移前请先移除同端口旧 EXILED 插件 |
| **QQ 接入（可选）** | 腾讯 QQ 开放平台官方机器人 或 NapCatQQ (OneBot 11) | 仅开启 Web 运维面板时可将 `Bot:Mode` 设为 `"None"` |
| **数据库（可选）** | MySQL 8.0+ | 用于 QQ 与 Steam 绑定、多服玩家战绩累计、数据库实时封禁及每日自动备份 |

## 发行包选型说明

前往 [GitHub Releases](https://github.com/jikekei/Server_Qchat/releases) 下载两个压缩包：**主程序包** + **对应游戏版本的 LabAPI 插件包**。

| 压缩包类型 | 文件名示例 | 适用环境与说明 |
| --- | --- | --- |
| **Windows 主程序包** | `Server_Qcha.Bot-vX.Y.Z-win-x64.zip` | 含 `Server_Qcha.Bot.exe`、`Server_Qcha.Daemon.exe`、`runtime/`、`wwwroot/` 及一键 `.bat` 脚本 |
| **Linux 主程序包** | `Server_Qcha.Bot-vX.Y.Z-linux-x64.zip` | 含 Linux x64 自包含可执行程序 `Server_Qcha.Bot`、`Server_Qcha.Daemon` 与 `wwwroot/` |
| **LabAPI 插件（稳定版游戏服）** | `Server_Qcha-LabAPI-v2.4.0.zip` | 适用于基于 LabAPI `1.1.7` 的常规 SCP:SL 专用服务器 |
| **LabAPI 插件（15.0 测试服）** | `Server_Qcha-LabAPI-scpsl-15-public-beta-*.zip` | 适用于 **SCP:SL 15.0 Public Beta**（随服内置 LabAPI `1.2.0`） |

## 四步完成部署

### 第一步：解压主程序并创建私有配置

将主程序包解压至独立目录（如 Windows `C:\Server_Qcha\` 或 Linux `/opt/server_qcha/`）。**不要直接把密钥写进 `appsettings.json`**，推荐复制一份 `appsettings.Local.json` 存放本地路径和密钥（升级版本时不会被新包覆盖）：

```powershell
# Windows PowerShell
Copy-Item appsettings.Example.json appsettings.Local.json
```

```bash
# Linux Bash
cp appsettings.Example.json appsettings.Local.json
chmod +x Server_Qcha.Bot Server_Qcha.Daemon
```

编辑 `appsettings.Local.json`，重点配置以下核心字段（建议分别生成至少 **24 位高强度随机字符串**作为 `DaemonToken` 与 `AuthToken`）：

```json
{
  "WebPanel": {
    "Enabled": true,
    "Host": "127.0.0.1",
    "Port": 8080
  },
  "LocalAdmin": {
    "Enabled": true,
    "Mode": "Daemon",
    "DaemonUri": "http://127.0.0.1:10090",
    "DaemonToken": "请替换为24位以上高强度随机密钥_Daemon",
    "AutoStartDaemon": true,
    "Servers": [
      {
        "Id": "main",
        "Name": "1号主服",
        "ExecutablePath": "C:\\Program Files (x86)\\Steam\\steamapps\\common\\SCP Secret Laboratory Dedicated Server\\SCPSL.exe",
        "GamePort": 7777,
        "AutoStart": false
      }
    ]
  },
  "SocketServer": {
    "Host": "127.0.0.1",
    "Ports": [ 10087 ],
    "NotificationHost": "127.0.0.1",
    "NotificationPort": 10088,
    "AuthToken": "请替换为24位以上高强度随机密钥_Plugin"
  }
}
```

::: info 多实例与 Linux 路径提示
- Linux 下的 `ExecutablePath` 指向服务端安装目录内的 `SCPSL.x86_64`（系统出于安全限制仅允许可执行文件名 `SCPSL.exe` 或 `SCPSL.x86_64`）。
- 若托管多台游戏服，在 `LocalAdmin:Servers` 中依次添加实例，并在 `SocketServer:Ports` 中填入各服对应的插件命令端口（如 `[ 10087, 10089, 10091 ]`）。
:::

### 第二步：启动服务并登录 Web 面板

- **Windows 推荐启动方式**：
  - 双击 **`一键启动(守护+机器人).bat`**（先后拉起守护进程窗口与机器人控制台窗口）；或
  - 直接运行 **`Server_Qcha.Bot.exe`**（当 `"AutoStartDaemon": true` 时，Bot 会自动检测并在后台静默拉起 `Server_Qcha.Daemon.exe`）。
- **Linux 启动方式**：
  - 执行 `./Server_Qcha.Bot`（可配合 `systemd`、`tmux` 或 `screen` 常驻运行）。

首次启动时，控制台会打印一次性随机生成的超级管理员初始密码：

```text
===== Web 面板 Qridge =====
  登录地址 : http://127.0.0.1:8080/
  用户名   : admin
  密　码   : aB3#dE9$kL
  （首次登录后请立即在「账号管理」中修改密码）
=========================================
```

打开浏览器访问 `http://127.0.0.1:8080/` 登录，进入 **「服务器进程」** 页面即可看到守护进程实时监控卡片与配置好的游戏服实例。

### 第三步：部署 LabAPI 游戏服务端插件

1. 解压与游戏版本匹配的 LabAPI 插件包：
   - 将 `Server_Qcha.dll` 放入游戏配置目录下的 `LabAPI/plugins/<游戏端口>/`（例如 `7777`）：
     - **Windows**：`%APPDATA%\SCP Secret Laboratory\LabAPI\plugins\7777\Server_Qcha.dll`
     - **Linux**：`~/.config/SCP Secret Laboratory/LabAPI/plugins/7777/Server_Qcha.dll`
   - 将同包内 `dependencies/` 中的所有依赖 DLL（含在线热生效权限组必需的 `0Harmony.dll`）放入对应版本的依赖目录：
     - **SCP:SL 15.0 Public Beta**：`LabAPI/dependencies/<游戏端口>/`
     - **常规稳定版 SCP:SL (LabAPI 1.1.7)**：`LabAPI/plugins/<游戏端口>/dependencies/`
2. 在 Web 面板点击 **「启动」** 拉起一次游戏服，LabAPI 会自动生成 `LabAPI/configs/<游戏端口>/Server_Qcha/config.yml`。
3. 编辑该 `config.yml`，确保 `auth_token` 与主程序 `SocketServer:AuthToken` **逐字一致**：

```yaml
tcp_port: 10087
ip: 127.0.0.1
server_name: 1号主服
bot_ip: 127.0.0.1
bot_port: 10088
auth_token: 请替换为24位以上高强度随机密钥_Plugin
debug: false
```

4. 在控制台输入 `reload configs` 或通过面板重启一次游戏服完成接入。

### 第四步：连通性自检清单

1. **守护链路**：「服务器进程」顶部卡片显示守护进程 **运行中**，可查看 PID、工作集内存与运行时长。
2. **原生管道**：启动游戏服后，实时控制台正常滚动彩色日志，心跳状态指示正常。
3. **插件双向通信**：「服务器总览」中服务器显示在线，「多服交互」可弹出在线玩家列表（无 `Unauthorized` 报错）。
4. **群服联动（如启用 QQ 机器人）**：QQ 群发送 `cx`（官方机器人需 `@机器人 cx`）正常回复；游戏内按 `~` 输入 `.ac 测试报警` 可在目标管理群收到告警通知。

## 典型部署拓扑与防火墙矩阵

### 单机同机部署（推荐方案）

当 `Server_Qcha.Bot`、`Server_Qcha.Daemon` 与 `SCPSL` 游戏服部署在同一台机器上时：
- **内部端口全走本地回环（`127.0.0.1`）**：`10090`（守护 API）、`10087`（插件命令）、`10088`（插件通知）全部仅绑定 `127.0.0.1`，无需在防火墙对外开放。
- **外部访问 Web 面板**：推荐通过 **Nginx / Caddy 反向代理 HTTPS** 到 `127.0.0.1:8080`；若需直连，将 `WebPanel:Host` 设为 `"0.0.0.0"` 并在安全组放行 `TCP 8080`。

### 跨机分布式集群部署

```mermaid
graph TB
  subgraph Master["中心管理机 (Server_Qcha.Bot)"]
    Panel["WebPanel (:8080)"]
    Notify["NotificationListener (:10088)"]
  end

  subgraph Node1["游戏宿主机 A (VPN / 私网)"]
    D1["Server_Qcha.Daemon (:10090)"]
    G1["SCPSL 1服 + LabAPI (:10087)"]
  end

  subgraph Node2["游戏宿主机 B (VPN / 私网)"]
    D2["Server_Qcha.Daemon (:10090)"]
    G2["SCPSL 2服 + LabAPI (:10087)"]
  end

  Panel -->|"HTTP + DaemonToken"| D1
  Panel -->|"HTTP + DaemonToken"| D2
  Panel -->|"TCP 命令 + HMAC AuthToken"| G1
  Panel -->|"TCP 命令 + HMAC AuthToken"| G2
  G1 -->|"TCP 注册/心跳/.ac + HMAC"| Notify
  G2 -->|"TCP 注册/心跳/.ac + HMAC"| Notify
```

::: warning 跨机网络安全边界
插件与 Bot 之间的 TCP 报文采用 **HMAC-SHA256 防重放签名鉴权**，但传输正文未经过 TLS 加密。跨主机部署请务必运行在 **云 VPC 私网或 WireGuard / Tailscale 虚拟专网** 内，并通过主机防火墙严格限制 `10087`、`10088`、`10090` 的来源 IP 白名单。
:::

## Windows 附带运维脚本速查

| 脚本名称 | 作用 | 适用场景 |
| --- | --- | --- |
| `一键启动(守护+机器人).bat` | 依次拉起独立守护进程与 Bot 控制台 | 日常开机、完整启动运维环境 |
| `启动守护进程(Daemon).bat` | 仅在后台启动 `Server_Qcha.Daemon.exe` | 仅需维持游戏服常驻守护，暂不开启面板时 |
| `停止守护进程.bat` | 安全终止后台守护进程及托管游戏服 | 停服维护、升级守护进程底层 Host 或关机前 |
