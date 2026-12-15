<script setup lang="ts">
import { computed, ref } from 'vue'
import { withBase } from 'vitepress'

const props = withDefaults(
  defineProps<{
    lang?: 'zh' | 'en'
  }>(),
  {
    lang: 'zh'
  }
)

const activePreview = ref<'panel' | 'topology'>('panel')

const isEn = computed(() => props.lang === 'en')

const copy = computed(() => {
  if (isEn.value) {
    return {
      statusBadge: 'Standalone Daemon · Zero-Drop Restarts',
      title: 'Server_Qcha',
      codename: 'Qridge',
      headline: 'Move SCP:SL server operations out of local terminal windows and into the browser.',
      subhead:
        'Game servers run under a standalone supervisor process. Update or restart the web panel and QQ bot at any time while active rounds keep running.',
      primaryCta: { text: 'Quick Start in 5 Minutes', link: '/en/guide/quick-start' },
      secondaryCta: { text: 'Configuration Dictionary', link: '/en/reference/configuration' },
      releaseCta: { text: 'Download Releases', link: 'https://github.com/jikekei/Server_Qchat/releases' },
      channelTitle: 'Current Release Channels',
      channelBody:
        'Latest Stable: v2.4.3 (MySQL daily backups, multi-token Ops API, staged SteamCMD updates). Pre-release: v2.4.4-beta.5 (LabAPI-only policy, SCP:SL 15.0 Public Beta support, Steam branch picker, and hot-swappable daemon manager).',
      tabPanel: 'Web Panel View',
      tabTopology: 'Zero-Drop Process Topology',
      panelImg: '/images/fwqylt-en.png',
      panelAlt: 'Qridge web operations panel in English',
      windowHost: '127.0.0.1:8080 · Daemon Online',
      topologyNodes: [
        {
          layer: 'Control & Community Hub',
          bin: 'Server_Qcha.Bot',
          port: 'HTTP :8080 · Notify :10088',
          desc: 'Serves the Vue 3 web panel, RBAC, audit logs, Official QQ v2 / NapCat dual bot engine, and /api/ops/v1 REST endpoints. Safe to restart anytime.'
        },
        {
          layer: 'Persistent Supervisor',
          bin: 'Server_Qcha.Daemon',
          port: 'Internal HTTP :10090',
          desc: 'Owns SCPSL child processes via native -console / -id / -heartbeat pipes, hang FSM recovery, 2 GiB round-end memory reclaim, and .qcha-staging updates.'
        },
        {
          layer: 'In-Game Bridge',
          bin: 'Server_Qcha.dll (LabAPI)',
          port: 'HMAC TCP :10087',
          desc: 'Executes commands, hot-applies config_remoteadmin.txt via QGA1 frames, pushes .ac alerts in 50ms, and enforces MySQL stats & bans.'
        }
      ],
      capabilitiesHeading: 'Built to replace official LocalAdmin in production clusters',
      capabilities: [
        {
          tag: 'Process Decoupling',
          title: 'Standalone Daemon & Hot-Swappable Manager',
          body: 'Implements the native LocalAdmin console pipe and 0x17 heartbeat state machine, plus a 4-restarts-per-480s circuit breaker against crash loops.'
        },
        {
          tag: 'SteamCMD Staging',
          title: 'Zero-Downtime Updates & Auto-Rollback',
          body: 'Stages builds in .qcha-staging while players finish the round, supports Steam beta branches, and rolls back automatically if no heartbeat arrives within 180s.'
        },
        {
          tag: 'QGA1 Protocol',
          title: 'Live In-Game Admin & Group Editor',
          body: 'Edit config_remoteadmin.txt badges, permission flags, personal overrides, and cross-server group copies in the browser—applied live without server restarts.'
        },
        {
          tag: 'Dual QQ Engine',
          title: 'Official QQ OpenAPI v2 & NapCat OneBot 11',
          body: 'Hot-switch bot engines without restarting, sync /v2/panels admin-gated menus, and push in-game .ac player reports straight to your staff QQ group.'
        },
        {
          tag: 'MySQL & Backups',
          title: 'Cross-Server Stats, Instant Bans & 03:00 Backups',
          body: 'Accumulates player stats (honoring DNT), kicks database-banned accounts within ~5s, and writes daily compressed .sql.gz archives with GFS retention.'
        },
        {
          tag: 'Automation & Light Edition',
          title: '/api/ops/v1 REST API & Zero-Plugin Edition',
          body: 'Issue named Bearer tokens for log streaming and bot commands—or run standalone Server_Qchat_API (<30 MB RAM) for zero-plugin player count queries.'
        }
      ],
      routesHeading: 'Jump straight to your workflow',
      routes: [
        {
          role: 'First-time Deployment',
          title: 'Quick Start & Topologies',
          desc: 'Self-contained Windows/Linux setup, loopback vs multi-host VPN firewall matrix.',
          link: '/en/guide/quick-start'
        },
        {
          role: 'Daily Cluster Ops',
          title: 'Web Panel & SteamCMD Guide',
          desc: 'Daemon monitor, memory reclaim, staged updates, RBAC permissions, and live Game Admin.',
          link: '/en/guide/web-panel'
        },
        {
          role: 'Community Bridge',
          title: 'QQ Bot & .ac Alerts',
          desc: 'Official QQ Bot vs NapCat setup, admin whitelists, and full command reference.',
          link: '/en/guide/qq-bot'
        },
        {
          role: 'Game Server & DB',
          title: 'LabAPI Plugin & MySQL',
          desc: 'SCP:SL 15.0 Beta vs 14.x dependency layout, 0Harmony.dll, stats, bans, and backups.',
          link: '/en/guide/labapi-mysql'
        },
        {
          role: 'Zero-Plugin Option',
          title: 'Lightweight Server_Qchat_API',
          desc: '1-minute NapCat WebSocket bot querying public list APIs with zero game plugins.',
          link: '/en/guide/lightweight-api'
        },
        {
          role: 'Lookup & Troubleshooting',
          title: 'Full Config Dictionary & FAQ',
          desc: 'Every appsettings.Local.json and config.yml key, port table, and common fixes.',
          link: '/en/reference/configuration'
        }
      ]
    }
  }

  return {
    statusBadge: '独立守护常驻 · 面板与机器人重启零掉线',
    title: 'Server_Qcha',
    codename: 'Qridge',
    headline: '把 SCP:SL 游戏服从本地黑框命令行搬进浏览器。',
    subhead:
      '底层游戏进程由独立常驻守护进程 Server_Qcha.Daemon 接管。日常更新面板、热切换 QQ 机器人引擎或重启管理端，在线对局与玩家连接毫发无损。',
    primaryCta: { text: '5 分钟快速部署', link: '/guide/quick-start' },
    secondaryCta: { text: '查阅配置参考字典', link: '/reference/configuration' },
    releaseCta: { text: '下载最新发行包', link: 'https://github.com/jikekei/Server_Qchat/releases' },
    channelTitle: '当前双版本通道速览',
    channelBody:
      '最新正式版 v2.4.3（含 MySQL 每日自动 .sql.gz 备份、多令牌运维 API、SteamCMD 暂存回滚）；最新预发布版 v2.4.4-beta.5（自 beta.3 起全面转向官方 LabAPI 并原生支持 SCP:SL 15.0 Public Beta，新增 Steam 分支选择、面板内系统更新与守护管理进程热切换）。',
    tabPanel: 'Web 运维面板实拍',
    tabTopology: '三层解耦防掉线拓扑',
    panelImg: '/images/fwqylt-cn.png',
    panelAlt: 'Qridge 中文网页运维面板总览界面',
    windowHost: '127.0.0.1:8080 · 守护进程运行中',
    topologyNodes: [
      {
        layer: '控制与社群中枢（随时可重启/升级）',
        bin: 'Server_Qcha.Bot',
        port: 'HTTP :8080 · 通知监听 :10088',
        desc: '承载响应式 Web 面板、多账号 RBAC、操作审计、官方 QQ v2 / NapCat 双引擎机器人、MySQL 定时备份与 /api/ops/v1 接口。'
      },
      {
        layer: '独立常驻守护层（进程父级隔离）',
        bin: 'Server_Qcha.Daemon',
        port: '内部鉴权 HTTP :10090',
        desc: '完整实现官方 LocalAdmin 原生 -console / -id / -heartbeat 管道协议、静默卡死状态机、2 GiB 回合末无感内存回收与 SteamCMD 后台暂存。'
      },
      {
        layer: '游戏服务端桥接层（按端口隔离）',
        bin: 'Server_Qcha.dll (LabAPI)',
        port: 'HMAC-SHA256 TCP :10087',
        desc: '执行群服指令、通过 QGA1 事务帧在线热生效 config_remoteadmin.txt 管理员权限、50ms 推送游戏内 .ac 报警并同步 MySQL 封禁。'
      }
    ],
    capabilitiesHeading: '为多服集群实战打造，彻底告别官方黑框 LocalAdmin',
    capabilities: [
      {
        tag: '进程生命周期解耦',
        title: '独立常驻守护与心跳有限状态机',
        body: '原生接管控制台二进制帧与 0x17 主线程心跳检测，内置 480 秒最多连续 4 次重启的滑动窗口熔断机制，兼顾假死自愈与防死循环保护。'
      },
      {
        tag: 'SteamCMD 在线暂存',
        title: '对局中后台下载 · 回合末切换 · 失败自动回滚',
        body: '在 .qcha-staging 暂存更新目标 Steam 分支（含密码分支），自动下发 restartnextround 无感切换；180 秒内无心跳立即自动回退旧版。'
      },
      {
        tag: 'QGA1 权限帧协议',
        title: '游戏内管理员与权限组可视化热接管',
        body: '浏览器内直接勾选权限、定制徽章颜色、配置个人权限覆盖并一键跨服复制权限组；依托 Harmony 内存态实时生效，撤销权限无需重启游戏服。'
      },
      {
        tag: '双引擎群服联动',
        title: '腾讯官方 QQ 机器人 (v2) 与 NapCat 在线热切换',
        body: '支持一键同步腾讯官方 /v2/panels 快捷指令菜单（管理指令自动隐藏），游戏内输入 .ac 秒推管理群并同步触发同局管理员 10 秒屏幕告警。'
      },
      {
        tag: '数据资产闭环',
        title: 'MySQL 跨服战绩、秒级联动封禁与 03:00 自动备份',
        body: '无缝兼容幻梦银河表结构，遵守客户端 DNT 隐私标记；面板封禁 5 秒内全服踢出命中账号，每日自动生成高压缩 .sql.gz 备份。'
      },
      {
        tag: '开放接口与轻量分支',
        title: '/api/ops/v1 运维 REST 接口 & 零插件查服版',
        body: '支持多命名 Bearer 令牌流式读取归档日志与调用机器人指令；同时提供无需任何游戏插件、仅占 <30MB 内存的 Server_Qchat_API 独立查服端。'
      }
    ],
    routesHeading: '按运维场景直达文档',
    routes: [
      {
        role: '新手服主首次上线',
        title: '快速上手与全平台部署',
        desc: 'Windows / Linux 自包含包配置、单机回环与跨机 VPN 集群防火墙矩阵。',
        link: '/guide/quick-start'
      },
      {
        role: '理解防掉线与自愈',
        title: '系统架构与独立守护详解',
        desc: '原生管道接管原理、心跳 FSM 状态图、内存自动回收与守护热切换。',
        link: '/guide/architecture'
      },
      {
        role: '日常面板与版本管理',
        title: 'Web 运维面板全功能指南',
        desc: 'SteamCMD 暂存更新与共享回滚、系统在线更新、RBAC 权限与游戏管理员。',
        link: '/guide/web-panel'
      },
      {
        role: '配置 QQ 群查服控服',
        title: 'QQ 机器人双引擎与指令大全',
        desc: '官方 OpenAPI v2 与 NapCat 配置、严格管理员白名单、指令速查表与 .ac 报警。',
        link: '/guide/qq-bot'
      },
      {
        role: '服务端插件与数据库',
        title: 'LabAPI 插件与 MySQL 集成',
        desc: '15.0 Public Beta 与稳定版依赖目录对照、0Harmony.dll、战绩封禁与自动备份。',
        link: '/guide/labapi-mysql'
      },
      {
        role: '查参数 / 接协议 / 排故障',
        title: '配置参考字典 · 运维 API · FAQ',
        desc: 'appsettings.Local.json 与 config.yml 全字段速查、v2/QGA1 报文规范及常见报错处理。',
        link: '/reference/configuration'
      }
    ]
  }
})
</script>

<template>
  <div class="qridge-landing">
    <section class="qridge-hero" aria-labelledby="qridge-hero-title">
      <div class="qridge-hero-copy">
        <div class="qridge-status-pill">
          <span class="qridge-status-dot" aria-hidden="true" />
          <span>{{ copy.statusBadge }}</span>
        </div>

        <h1 id="qridge-hero-title" class="qridge-title">
          <span>{{ copy.title }}</span>
          <span class="qridge-codename">{{ copy.codename }}</span>
        </h1>

        <p class="qridge-headline">{{ copy.headline }}</p>
        <p class="qridge-subhead">{{ copy.subhead }}</p>

        <div class="qridge-actions">
          <a class="qridge-btn qridge-btn-primary" :href="withBase(copy.primaryCta.link)">
            {{ copy.primaryCta.text }}
          </a>
          <a class="qridge-btn qridge-btn-secondary" :href="withBase(copy.secondaryCta.link)">
            {{ copy.secondaryCta.text }}
          </a>
          <a
            class="qridge-btn qridge-btn-ghost"
            :href="copy.releaseCta.link"
            target="_blank"
            rel="noreferrer"
          >
            {{ copy.releaseCta.text }}
          </a>
        </div>

        <div class="qridge-telemetry-strip" aria-label="Default service ports and stack">
          <svg
            class="qridge-ecg-svg"
            viewBox="0 0 210 36"
            aria-hidden="true"
            focusable="false"
          >
            <path
              d="M4 20 H44 L50 13 L56 25 L63 4 L71 32 L78 15 L84 20 H134 L140 13 L146 25 L153 4 L161 32 L168 15 L174 20 H206"
              fill="none"
              stroke="currentColor"
              stroke-width="2.2"
              stroke-linecap="round"
              stroke-linejoin="round"
            />
          </svg>
          <div class="qridge-port-chips">
            <code>Web :8080</code>
            <code>Daemon :10090</code>
            <code>TCP :10087/:10088</code>
            <code>.NET 8 · LabAPI</code>
          </div>
        </div>
      </div>

      <div class="qridge-hero-stage">
        <div class="qridge-console-frame">
          <div class="qridge-console-bar">
            <div class="qridge-window-dots" aria-hidden="true">
              <span /><span /><span />
            </div>
            <code class="qridge-window-host">{{ copy.windowHost }}</code>
            <div class="qridge-stage-tabs" role="tablist" aria-label="Preview mode">
              <button
                type="button"
                role="tab"
                :aria-selected="activePreview === 'panel'"
                :class="['qridge-stage-tab', { active: activePreview === 'panel' }]"
                @click="activePreview = 'panel'"
              >
                {{ copy.tabPanel }}
              </button>
              <button
                type="button"
                role="tab"
                :aria-selected="activePreview === 'topology'"
                :class="['qridge-stage-tab', { active: activePreview === 'topology' }]"
                @click="activePreview = 'topology'"
              >
                {{ copy.tabTopology }}
              </button>
            </div>
          </div>

          <div v-if="activePreview === 'panel'" class="qridge-stage-body qridge-stage-image">
            <img
              :src="withBase(copy.panelImg)"
              :alt="copy.panelAlt"
              width="1280"
              height="620"
              fetchpriority="high"
            />
          </div>

          <div v-else class="qridge-stage-body qridge-stage-topology">
            <div
              v-for="(node, idx) in copy.topologyNodes"
              :key="node.bin"
              class="qridge-topo-item"
            >
              <div class="qridge-topo-head">
                <span class="qridge-topo-layer">{{ node.layer }}</span>
                <code class="qridge-topo-port">{{ node.port }}</code>
              </div>
              <div class="qridge-topo-bin">{{ node.bin }}</div>
              <p class="qridge-topo-desc">{{ node.desc }}</p>
              <div v-if="idx < copy.topologyNodes.length - 1" class="qridge-topo-link" aria-hidden="true">
                ⇅
              </div>
            </div>
          </div>
        </div>
      </div>
    </section>

    <section class="qridge-channel-banner" aria-labelledby="qridge-channel-heading">
      <div class="qridge-channel-label" id="qridge-channel-heading">{{ copy.channelTitle }}</div>
      <p class="qridge-channel-text">{{ copy.channelBody }}</p>
    </section>

    <section class="qridge-section" aria-labelledby="qridge-cap-heading">
      <h2 id="qridge-cap-heading" class="qridge-section-title">{{ copy.capabilitiesHeading }}</h2>
      <div class="qridge-ledger-grid">
        <article v-for="item in copy.capabilities" :key="item.title" class="qridge-ledger-item">
          <div class="qridge-ledger-tag">{{ item.tag }}</div>
          <h3 class="qridge-ledger-title">{{ item.title }}</h3>
          <p class="qridge-ledger-body">{{ item.body }}</p>
        </article>
      </div>
    </section>

    <section class="qridge-section" aria-labelledby="qridge-route-heading">
      <h2 id="qridge-route-heading" class="qridge-section-title">{{ copy.routesHeading }}</h2>
      <div class="qridge-route-grid">
        <a
          v-for="route in copy.routes"
          :key="route.title"
          class="qridge-route-link"
          :href="withBase(route.link)"
        >
          <span class="qridge-route-role">{{ route.role }}</span>
          <strong class="qridge-route-title">{{ route.title }}</strong>
          <span class="qridge-route-desc">{{ route.desc }}</span>
        </a>
      </div>
    </section>
  </div>
</template>
