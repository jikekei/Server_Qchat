# LabAPI 服务端插件与 MySQL 数据库集成

`Server_Qcha.dll` 是驻留在 **SCP: Secret Laboratory** 服务端内部的轻量桥接插件，负责处理双向 HMAC TCP 通信、在线热应用 `config_remoteadmin.txt` 管理员配置、剔除 `Dedicated Server` 假人，以及对接 MySQL 实现跨服战绩统计与实时数据库封禁。

::: warning 全面转向官方 LabAPI 插件生态
自 `v2.4.4-beta.3` 起，项目**仅维护和发布 Northwood 官方 LabAPI 插件**，停止维护和分发 EXILED 插件。从旧版迁移时，请务必先删除同端口下的旧 EXILED `Server_Qcha.dll`，避免双插件同时加载冲突（旧 `config.yml` 配置键名可直接复用）。
:::

## 游戏版本与插件包目录对照

请严格按您的游戏服版本选择对应的 LabAPI 插件包与依赖存放目录：

| 游戏服务端版本 | LabAPI 版本 | 发行包文件名 | `Server_Qcha.dll` 路径 | 包内 `dependencies/` 存放路径 |
| --- | --- | --- | --- | --- |
| **SCP:SL 15.0 Public Beta** | 随服内置 `1.2.0` | `Server_Qcha-LabAPI-scpsl-15-public-beta-*.zip` | `LabAPI/plugins/<端口>/` | **`LabAPI/dependencies/<端口>/`** |
| **常规稳定版 SCP:SL (14.x)** | `1.1.7` | `Server_Qcha-LabAPI-v2.4.0.zip` | `LabAPI/plugins/<端口>/` | **`LabAPI/plugins/<端口>/dependencies/`** |

- **系统配置根目录**：Windows 为 `%APPDATA%\SCP Secret Laboratory\LabAPI\`；Linux 为 `~/.config/SCP Secret Laboratory/LabAPI/`。
- **关键依赖提醒**：务必将同一 ZIP 包内 `dependencies/` 中的全部 DLL（尤其是热应用管理员权限所必需的 **`0Harmony.dll`** 及 MySQL 驱动）部署到上表对应目录，切勿混用不同构建版本的依赖。

## 多服按端口部署示例

1. 将 `Server_Qcha.dll` 分别放入各实例端口目录（如 `LabAPI/plugins/7777/` 与 `LabAPI/plugins/7778/`）；
2. 启动一次服务器自动生成 `LabAPI/configs/<端口>/Server_Qcha/config.yml`（插件总启用开关由同目录 `properties.yml` 的 `is_enabled` 控制）；
3. 为不同实例分配不同的 `tcp_port`（如 1服 `10087`、2服 `10089`），并填入 Bot 端的 `SocketServer:Ports` 列表；所有实例的 `auth_token` 与 Bot 端保持一致：

```yaml
tcp_port: 10087
ip: 127.0.0.1
server_name: 1号主服
display_mode: 2
content_text: ""
bot_ip: 127.0.0.1
bot_port: 10088
auth_token: 请填写与Bot端完全一致的24位以上强随机密钥
sort_order: 1
connect_host: ""
debug: false
database_connection_string: ""
database_player_stats_enabled: true
```

## MySQL 玩家战绩与跨服实时封禁（`v2.4.0+`）

接入同一个 MySQL 数据库即可打通群内 `/bd` 绑定、`/me` 跨服生涯战绩与全集群秒级联动封禁：

1. **一键建表（兼容幻梦银河数据库）**：在 Bot 端配置 `MySql:ConnectionString` 后，打开 Web 面板 **「数据库管理 → 初始化数据库表」** 自动创建 `PlayerData` 与 `BanPlayerData` 表（已有幻梦银河数据库可直接无缝复用原表）。
2. **最小权限插件数据库账号**：建议为游戏服插件单独创建低权限 MySQL 账号（仅授予 `PlayerData` 的 `SELECT, INSERT, UPDATE` 与 `BanPlayerData` 的 `SELECT`），写入插件 `config.yml`：

```yaml
database_connection_string: "Server=127.0.0.1;Port=3306;Database=scpsl;User ID=qcha_game;Password=专用强密码;"
database_player_stats_enabled: true
```

3. **DNT 隐私合规与防重复统计**：开启客户端「请勿追踪（Do Not Track）」的玩家不会记录统计；若同台服务器已有其他插件向同一张 `PlayerData` 写战绩，可设 `database_player_stats_enabled: false` 仅保留封禁检查。
4. **5 秒级跨服封禁踢出**：面板按完整账号 ID（如 `76561198000000000@steam`）录入封禁后，各服插件在玩家进服及在线巡检时按数据库统一时间核对有效封禁，命中后通常 **5 秒内自动踢出**；面板解封后立即可重连。

## MySQL 每日自动备份与一键手动备份（`v2.4.3+`）

- **每日 `03:00` 自动归档与补跑**：默认在宿主机本地时间每天 `03:00` 自动备份；当时未运行的 Bot 会在当天稍后启动时自动补跑，瞬时失败每 15 分钟重试。
- **自动配置 `mysqldump`**：系统优先调用 `PATH` 中兼容的 `mysqldump`；Windows / Linux x64 缺失客户端时会自动从 MySQL 官方 CDN 下载并缓存至 `data/tools/` 永久复用。
- **高压缩 `.sql.gz` 与分级留存**：备份保存在 `data/mysql-backups/`，自动保留 **最近 5 份日备份**、**最近 5 份月度首日备份**，以及**所有年度首日备份（永久保留）**；随时可在面板「数据库管理 → MySQL 备份」手动触发。
