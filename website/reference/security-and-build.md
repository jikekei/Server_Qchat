# 安全基线、源码构建与迁移指南

本页汇总生产环境安全加固规范、从源码编译打包与测试流程、GitHub Actions 自动化发布机制，以及旧版 EXILED 插件迁移至官方 LabAPI 的操作步骤。

## 生产环境安全加固清单

1. **配置高熵随机通信密钥**：为 `LocalAdmin:DaemonToken` 与 `SocketServer:AuthToken`（连同各服插件 `auth_token`）分别生成**至少 24 位随机字符串**，切勿留空或使用历史示例密钥 `QchaSecret_123`。
2. **默认保持回环监听（`127.0.0.1`）**：同机部署时，`10090`、`10087`、`10088` 与 MySQL `3306` 均只绑定 `127.0.0.1`；Web 面板对公网开放时优先走 Nginx / Caddy HTTPS 反向代理。
3. **跨机集群走私网或 VPN**：插件与 Bot 间的 TCP 信道带 HMAC-SHA256 签名防重放，但未做 TLS 加密；跨主机部署请通过云 VPC 私网或 WireGuard / Tailscale 组网，并用防火墙限制来源 IP。
4. **显式锁定 QQ 管理员白名单**：配置 `Bot:AdminUserIds`（NapCat）或 `OfficialQq:AdminOpenIds`（官方），使高危控服指令仅认指定 ID，不依赖群管头衔。
5. **MySQL 最小权限账号**：为游戏服插件分配仅具备 `PlayerData` (`SELECT, INSERT, UPDATE`) 与 `BanPlayerData` (`SELECT`) 权限的专用数据库账号。
6. **严禁密钥入库**：所有线上密钥仅存放在被 `.gitignore` 忽略的 `appsettings.Local.json`、环境变量或 `data/` 目录中。

## 从源码编译与运行测试

项目通过 `global.json` 固定 **.NET 8 SDK**，NuGet 仅使用官方公开源。

### 1. 打包 `Server_Qcha.Bot` 与 `Server_Qcha.Daemon`

```powershell
# 生成 Windows x64 自包含发布目录（执行前目标目录须尚未存在）
./bot/scripts/Publish-Release.ps1 -Runtime win-x64 -OutputDirectory dist/bot-win-x64

# 生成 Linux x64 自包含发布目录
./bot/scripts/Publish-Release.ps1 -Runtime linux-x64 -OutputDirectory dist/bot-linux-x64
```

### 2. 编译 LabAPI 游戏服务端插件（`server-labapi/`）

将 `SCPSL_REFERENCES` 环境变量指向本机专用服务器的 `SCPSL_Data/Managed` 目录（稳定版与 `15.0 Public Beta` 请分别在干净目录编译，避免混用 DLL）：

```powershell
$env:SCPSL_REFERENCES = "C:\Program Files (x86)\Steam\steamapps\common\SCP Secret Laboratory Dedicated Server\SCPSL_Data\Managed"
dotnet restore server-labapi/Server_Qcha.csproj
dotnet build server-labapi/Server_Qcha.csproj -c Release
```

### 3. 运行自动化测试

```powershell
cd bot
dotnet test tests/Server_Qcha.Bot.Tests/Server_Qcha.Bot.Tests.csproj -c Release
```

真实数据库只读连通测试（`LiveDatabaseTests`）默认自动 `Skip`，仅在显式设置 `QCHA_RUN_LIVE_DB_TESTS=1` 与专用只读测试库 `QCHA_TEST_MYSQL_CONNECTION_STRING` 时执行。

## CI/CD 与发布流水线

- **持续集成（`ci.yml`）**：在推送 `main`、提交 PR 及每周一定期运行，跨 Windows / Linux 测试共享协议、双端 TCP 监听回归、构建主程序与守护进程及轻量 `Server_Qchat_API`。
- **发行打包（`release.yml`）**：推送 `vX.Y.Z` 标签后自动生成 `win-x64` 与 `linux-x64` 自包含 ZIP，并在 Runner 内真实启动守护进程与 Bot 校验健康接口和 `wwwroot/` 静态资源，验证通过后上传至 GitHub Release 草稿。
- **在线文档站（`wiki-pages.yml`）**：自动构建 `website/` VitePress 双语站点并部署至 GitHub Pages。

## 旧版 EXILED 插件迁移至 LabAPI

自 `v2.4.4-beta.3` 起项目已停止维护 EXILED 插件，迁移只需 3 步：
1. **移除同端口旧 EXILED 插件**：删除 `EXILED/Plugins/` 下的 `Server_Qcha.dll`，切勿在同一端口同时加载两套框架的插件；
2. **部署 LabAPI 插件与 `0Harmony.dll`**：按 [LabAPI 插件与 MySQL](/guide/labapi-mysql) 将新 DLL 与 `dependencies/` 放入对应端口目录；
3. **直接复用旧配置键值**：LabAPI 版 `config.yml` 键名与通信协议 100% 兼容，Bot 端无需改动任何配置（启用开关改由同目录 `properties.yml` 的 `is_enabled` 控制）。
