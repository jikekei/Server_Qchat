# QQ 机器人双引擎接入与群服联动大全

**Server_Qcha (Qridge)** 内置统一的群服指令分发总线，同时支持 **腾讯 QQ 官方机器人开放平台（OpenAPI v2）** 与社区主流的 **NapCatQQ（OneBot 11）** 双引擎，支持 `Both` 双轨并行或在 Web 面板中零宕机在线热切换。

## 双引擎方案对比

| 特性维度 | 方案 A：QQ 官方机器人 (OpenAPI v2) | 方案 B：NapCatQQ (OneBot 11) |
| --- | --- | --- |
| **接入协议** | 腾讯官方 HTTPS OpenAPI v2 + 官方 WebSocket | OneBot 11 正向 WebSocket（默认端口 `6700`） |
| **合规与风控** | **零封号风险**，腾讯官方开放接口，长期稳定 | 依赖第三方 NTQQ 框架协议，受客户端风控影响 |
| **群聊触发方式** | 群内必须 **`@机器人 <指令>`**（私聊无需 `@`） | 群内直接发送文本（如 `cx`、`#1`），无需 `@` |
| **官方快捷菜单** | 支持一键同步聊天框 `/v2/panels` 指令面板，管理指令自动 `only_admin` 隐藏 | 无官方客户端菜单面板 |
| **长文本与频控** | 自动托管 `msg_id` / `msg_seq` 回复配额，超出 `MaxTextLength` 自动分段 | 限制宽松，单条直发长文本 |

## 方案 A：接入腾讯 QQ 官方机器人（推荐合规方案）

1. 登录 [QQ 开放平台 (q.qq.com)](https://q.qq.com/) 创建机器人应用，获取 **`AppId`** 与 **`ClientSecret`**（测试阶段请将测试群加入开放平台沙箱白名单）。
2. 在 `appsettings.Local.json` 中配置：

```json
{
  "Bot": {
    "Mode": "Official"
  },
  "OfficialQq": {
    "ApiBase": "https://api.bot.qq.com",
    "AppId": "102xxxxxx",
    "ClientSecret": "在此填写开放平台ClientSecret",
    "Sandbox": false,
    "Intents": 33554432,
    "MaxTextLength": 800,
    "AllowActivePush": false,
    "AdminOpenIds": [ "管理员UserOpenId" ],
    "AllowedGroupOpenIds": [],
    "AcTargetGroupOpenId": "接收ac报警的目标群GroupOpenId"
  }
}
```

3. 启动后可在 Web 面板机器人设置页一键点击 **「同步指令面板」**，将系统指令集自动注册为腾讯官方输入框菜单（敏感管理指令自动标记 `only_admin: true`）。

## 方案 B：接入 NapCatQQ（OneBot 11 正向 WebSocket）

1. 在 NapCatQQ 网络设置中启用 **WebSocket 服务器（正向 WS）**，监听 `127.0.0.1:6700`。
2. 在 `appsettings.Local.json` 中配置：

```json
{
  "Bot": {
    "Mode": "NapCat",
    "AllowedGroupIds": [ 123456789 ],
    "AdminUserIds": [ 10001, 10002 ],
    "NotifyGroupIds": [ 123456789 ],
    "NotifyPrivateUserIds": [ 10001 ],
    "AcTargetGroupId": 123456789
  },
  "GoCqHttp": {
    "WsBaseUri": "ws://127.0.0.1:6700",
    "ReconnectDelaySeconds": 5,
    "MaxReconnectDelaySeconds": 30
  }
}
```

::: warning 强烈建议配置管理员严格白名单
显式填写 `Bot:AdminUserIds`（NapCat）或 `OfficialQq:AdminOpenIds`（官方）后，系统**严格只允许名单内的账号执行管理指令**，群主或群管理员身份不会自动放行，`NotifyPrivateUserIds` 通知名单也不会获得管理权限。
:::

## Web 面板在线零宕机热切换

进入 Web 面板「机器人管理」页面，随时可在下拉框中切换 `NapCat` / `Official` / `Both` / `None` 并点击保存应用——后台自动平滑断开旧连接并启动新引擎，无需重启 `Server_Qcha.Bot`。

## QQ 联动指令速查大全

### 全体玩家可用指令

| 指令格式 | 功能说明 | 示例 | 响应亮点 |
| --- | --- | --- | --- |
| `help` 或 `/help` | 查看当前可用指令列表 | `help` | 返回分类清晰的指令速查帮助 |
| `cx` 或 `/cx` | 汇总查询所有服务器的在线人数 | `cx` | 剔除 `Dedicated Server` 假人；自 `v2.4.3` 起**自动隐藏空服**，全服无人时返回暖服提示 |
| `info` 或 `/info` | 查看各服当前对局详情与阵营态势 | `info` | 显示回合时长（`hh:mm:ss`）、阵营分布与下波支援刷新秒数 |
| `#<服号>` | 穿透查看指定服务器在线玩家清单 | `#1` | 列出该服全体在线玩家的昵称、角色、SteamID 与延迟 |
| `/bd <Steam64>` | 将本人 QQ 绑定至 17 位 Steam64 ID | `/bd 76561198000000000` | 需配置 MySQL；写入 `PlayerData` 实现跨服身份互通 |
| `/me` | 查询本人绑定的跨服生涯战绩统计 | `/me` | 需配置 MySQL；返回累计游玩时长、击杀与阵亡数据 |

### 管理员专属运维指令

| 指令格式 | 功能说明 | 示例 | 执行效果 |
| --- | --- | --- | --- |
| `/bc <服号> <内容>` | 向指定服务器发送全服屏幕广播 | `/bc 1 本局结束后进行例行维护` | 该服全体在线玩家屏幕中央弹出广播公告 |
| `/round <服号>` | 重置并重新开始指定服务器当前回合 | `/round 1` | 下发 `rest`（内置保护：开局超过 60 秒默认拒绝重置） |
| `/ban <服号> <玩家ID> <时长> <原因>` | 踢出或封禁对局内违规玩家 | `/ban 1 12 120m 恶意攻击队友` | 即时封禁并踢出对应对局 PlayerId |
| `/setadmin <服号> <玩家ID> <组名>` | 为当局指定玩家临时分配权限组 | `/setadmin 1 5 admin` | 远程应急授权（持久化权限请用面板「游戏管理员」模块） |

## 游戏内 `.ac` 一键实时报警联动

玩家在游戏内按 **`~`** 唤出客户端控制台，输入 `.ac <举报或求助原因>`（例如 `.ac B层电梯口疑似锁头外挂，请管理核查`），即可在 **50 毫秒内**触发线上线下双重告警：

```mermaid
sequenceDiagram
  participant P as 游戏内玩家
  participant S as LabAPI 插件 (SCPSL)
  participant A as 同局在线管理员
  participant B as Server_Qcha.Bot
  participant Q as 目标 QQ 管理群

  P->>S: 控制台输入 .ac 举报或求助内容
  par 游戏内同步广播
    S->>A: 全体在线管理员屏幕正中央弹出 10 秒醒目告警
  and 后台异步 TCP 推送 (不阻塞游戏主线程)
    S->>B: 通知通道 (:10088) 发送带 HMAC 签名的 ac 事件包
    B->>Q: 立即推送含服名、举报人昵称、SteamID 与详情的告警卡片
  end
```
