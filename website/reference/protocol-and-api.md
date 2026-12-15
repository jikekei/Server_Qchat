# 运维 REST API、日志归档与底层通信协议

本页面向需要编写自动化运维脚本、接入外部监控平台、分页拉取历史归档日志，或开发第三方工具直接对接 `Server_Qcha.dll` 服务端插件的开发者。

## 第一部分：运维 REST API（`/api/ops/v1`）

### 启用与多令牌鉴权
1. 使用拥有 `accounts.manage` 权限的账号登录 Web 面板，进入 **「API 接口」** 启用运维 API；
2. 在 **「令牌管理」** 中按用途创建独立的命名令牌（支持多令牌并存与单独吊销，`data/operations-api.json` 仅保存哈希值，请在创建时复制保存原文）；
3. 如需调用进程启停或机器人指令接口，需开启「允许运维控制与机器人指令」开关（所有控制请求均写入审计日志）。

**请求头**：
```http
Authorization: Bearer <运维令牌>
Content-Type: application/json
```

### 接口清单（路径前缀 `/api/ops/v1`）

| 方法 | 路径 | 类别 | 用途说明 |
| --- | --- | --- | --- |
| `GET` | `/panel/logs` | 实时查询 | 获取当前 Bot 进程最近 2000 条运行日志 |
| `GET` | `/servers` | 实时查询 | 获取所有纳管服务器实例状态列表 |
| `GET` | `/servers/{id}` | 实时查询 | 获取单台服务器实例详细状态 |
| `GET` | `/servers/{id}/logs?after=0&limit=500` | 实时查询 | 增量轮询实例内存环形缓冲日志（基于 `seq` 游标；`truncated=true` 时改读归档） |
| `GET` | `/log-servers` | 历史归档 | 获取托管服务器数量 `count` 与实例列表 `servers` |
| `GET` | `/servers/{id}/log-dates` | 历史归档 | 列出该实例存在日志的全部日期、每日文件数与总字节数 |
| `GET` | `/servers/{id}/log-files?date=today` | 历史归档 | 列出当日或指定 `yyyy-MM-dd` 的全部归档日志文件 |
| `GET` | `/servers/{id}/archive?file=...&offset=0` | 历史归档 | 分页流式读取历史日志文件（把返回的 `next` 作为下一次 `offset` 直至 `more=false`） |
| `POST` | `/servers/{id}/start` | 运维控制 | 启动指定游戏服务器进程 |
| `POST` | `/servers/{id}/stop` | 运维控制 | 优雅停止指定游戏服务器进程 |
| `POST` | `/servers/{id}/restart` | 运维控制 | 优雅重启指定游戏服务器进程 |
| `POST` | `/bot/commands` | 运维控制 | 执行任意 QQ 机器人指令并通过 HTTP JSON 返回完整回复文本 |

### HTTP 调用 QQ 机器人指令示例

```bash
curl -X POST "http://127.0.0.1:8080/api/ops/v1/bot/commands" \
  -H "Authorization: Bearer YOUR_OPS_TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"command": "/cx"}'
```

::: info 绑定与个人战绩指令参数
调用 `/bd` 或 `/me` 时请求体需附带 `"senderId"`（NapCat 模式传 QQ 号字符串，官方模式传用户 `OpenID`）。
:::

### 原始控制台文件日志落盘格式

守护进程始终将完整采集流（含 `stdout` / `stderr` 与空行，不受面板实时过滤级别影响）按 UTF-8 保存至：

```text
localadmin-logs/<实例ID>/<yyyy-MM>/<yyyy-MM-dd>/<HH-mm-ss-fffffff>-<随机标识>.txt
```

## 第二部分：Bot 与游戏服插件双向 TCP 协议

系统使用两条职责分离的 **TCP 短连接**通道：
- **通道一（命令通道 `Bot -> Plugin`，默认 `10087`）**：查询人数、详情、玩家列表、广播、开局、重启回合、踢人封禁以及 `QGA1` 游戏管理员读写；
- **通道二（通知通道 `Plugin -> Bot`，默认 `10088`）**：插件启动注册 (`register`)、周期心跳 (`heartbeat`)、停服注销 (`unregister`) 与玩家 `.ac` 求助推送（由插件主动外连，天然穿透 NAT）。

### `v2` HMAC-SHA256 防重放鉴权封套

每条命令都必须采用如下 `v2` 签名封套：

```text
v2|{unix秒}|{nonce}|{base64(hmac-sha256)}|{UTF-8命令正文}
```

- **签名原文**：以 `AuthToken` 的 UTF-8 字节为密钥，对 `"{unix秒}\n{nonce}\n{命令正文}"` 三行计算 `HMAC-SHA256`；
- **防重放保护**：时间戳偏差不得超过 **`±120 秒`**，窗口内同一 `nonce` 不可复用；鉴权失败立即返回 `Unauthorized`。

### 基础命令与 `QGA1` 长度前缀扩展帧

| 命令正文 | 用途 | 说明 |
| --- | --- | --- |
| `cx` / `info` / `list` | 查询真实人数 / 对局详情 / 在线玩家 | 自动过滤 `Dedicated Server` |
| `start` / `rest` / `allrest` | 强制开局 / 重置当前回合 / 重启服务端 | `rest` 在开局满 60 秒后默认拒绝 |
| `bc&{消息}` / `ychhe&{消息}` | 全服广播 / 广播并同时锁定大厅 | 全体玩家屏幕中央展示 |
| `kick&{ID}&{原因}&{秒数}` | 按时长封禁或踢出指定对局玩家 | 即时执行惩处 |
| `game-admin-capabilities` | 探测游戏管理员扩展协议支持 | 新版插件返回 `QGA1`，旧插件触发升级提示 |

当读写数百 KB 的 `config_remoteadmin.txt` 管理员与权限组配置时，面板在 `v2` 封套外层加套 **`QGA1` 二进制长度帧**：

```text
[ 4 字节 ASCII "QGA1" ] + [ 4 字节大端序 UInt32 长度 ] + [ UTF-8 编码的 v2|...|game-admin&{JSON} ]
```

单帧响应上限 **`2 MiB`**，插件落盘前先写持久化事务日志并在运行时通过 Harmony 热更新内存权限树，中途异常可在下次启动自动回滚。
