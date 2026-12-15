# 轻量级无插件查服机器人（`Server_Qchat_API`）

`Server_Qchat_API` 是仓库内提供的**独立轻量级查服组件**，专为**仅需在 QQ 群快速查询 SCP:SL 在线人数**、且不希望在游戏服务端安装任何插件或配置额外端口的服主设计。

## 版本选型对比

| 功能维度 | `Server_Qchat_API`（轻量查服版） | `Server_Qcha / Qridge`（完整运维版） |
| --- | --- | --- |
| **定位场景** | 群内人数秒查，零侵入免维护 | 全栈守护托管、Web 运维面板、游戏内热管理与深度群服联动 |
| **游戏端插件** | **无需安装任何插件**（查询公共列表 API） | 需部署 `Server_Qcha.dll`（LabAPI 插件） |
| **进程守护与 SteamCMD 更新** | 不支持 | 内置 `Server_Qcha.Daemon` 守护、内存回收与暂存更新回滚 |
| **Web 运维面板** | 无 | 内置响应式 Web 控制台、RBAC、审计与游戏管理员热编辑 |
| **群内指令集** | 关键词（默认 `cx`）并发查询多服人数 | 全量查询、绑定、战绩、广播、封禁、回合重置及 `.ac` 报警 |
| **机器人协议** | OneBot 11 正向 WebSocket（NapCatQQ 等） | 双引擎：腾讯官方机器人 OpenAPI v2 + NapCatQQ |
| **资源开销** | 内存 `< 30 MB`，1 分钟开箱即用 | 完整生产级运维环境 |

## 三步快速上手

### 1. 开启 NapCatQQ 正向 WebSocket（端口 `6700`）

在 NapCatQQ 的 `config/onebot11_<QQ号>.json` 中启用本地 `6700` 正向 WebSocket 服务端：

```json
{
  "ws": {
    "enable": true,
    "host": "127.0.0.1",
    "port": 6700
  }
}
```

### 2. 配置 `Server_Qchat_API/appsettings.json`

填入服务器在 SCPSL 官方公共列表中的唯一数字 **Server ID**（通常为 5 位数字，如 `31146`）：

```json
{
  "App": {
    "WsBaseUri": "ws://localhost:6700",
    "CommandKeyword": "cx",
    "DefaultServers": [ 31146, 31150, 31160 ]
  }
}
```

| 参数项 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `App:WsBaseUri` | `string` | `"ws://localhost:6700"` | OneBot 11 正向 WebSocket 地址 |
| `App:CommandKeyword` | `string` | `"cx"` | 群聊触发关键词（不区分大小写，包含匹配） |
| `App:DefaultServers` | `int[]` | `[]` | 默认并发查询的服务器 ID 列表（支持后台静默载入） |

::: tip 环境变量覆盖
支持通过 `SERVER_QCHAT_API_` 前缀环境变量覆盖配置，例如：`SERVER_QCHAT_API_App__WsBaseUri=ws://127.0.0.1:6700`。
:::

### 3. 启动并在群内发送 `cx`

运行 `Server_Qchat_API.exe`（需 `.NET 6.0+` 或 `.NET 8.0` Runtime，且网络可访问 `https://api.scplist.kr/`）。已配置 `DefaultServers` 时直接回车即可载入，群内发送 `cx` 即刻并发返回各服在线人数：

```text
当前 - 1服
在线人数：18

当前 - 2服
在线人数：24

当前 - 3服
在线人数：0
```
