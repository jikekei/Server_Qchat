import { defineConfig } from 'vitepress'

function tokenizeCjkAndAscii(text: string): string[] {
  const normalized = text.toLowerCase()
  const asciiTokens = normalized.match(/[a-z0-9_./:-]+/g) ?? []
  const cjkRuns = normalized.match(/[\u4e00-\u9fff]+/g) ?? []
  const cjkTokens: string[] = []
  for (const run of cjkRuns) {
    if (run.length === 1) {
      cjkTokens.push(run)
    } else {
      for (let i = 0; i < run.length - 1; i++) {
        cjkTokens.push(run.slice(i, i + 2))
      }
      for (const ch of run) {
        cjkTokens.push(ch)
      }
    }
  }
  return Array.from(new Set([...asciiTokens, ...cjkTokens]))
}

export default defineConfig({
  base: '/Server_Qchat/',
  cleanUrls: true,
  lastUpdated: true,
  metaChunk: true,

  vite: {
    build: {
      chunkSizeWarningLimit: 1800
    }
  },

  head: [
    ['meta', { name: 'color-scheme', content: 'light dark' }],
    ['meta', { name: 'theme-color', content: '#0A0E14' }],
    ['link', { rel: 'icon', type: 'image/svg+xml', href: '/Server_Qchat/favicon.svg' }]
  ],

  markdown: {
    config(md) {
      const defaultFence =
        md.renderer.rules.fence ||
        ((tokens, idx, options, _env, self) => self.renderToken(tokens, idx, options))

      md.renderer.rules.fence = (tokens, idx, options, env, self) => {
        const token = tokens[idx]
        if (token.info.trim() === 'mermaid') {
          const encoded = encodeURIComponent(token.content)
          return `<MermaidDiagram code="${encoded}" />`
        }
        return defaultFence(tokens, idx, options, env, self)
      }
    }
  },

  themeConfig: {
    logo: '/favicon.svg',
    siteTitle: 'Server_Qcha · Qridge',
    socialLinks: [
      { icon: 'github', link: 'https://github.com/jikekei/Server_Qchat' }
    ],
    search: {
      provider: 'local',
      options: {
        miniSearch: {
          options: {
            tokenize: tokenizeCjkAndAscii
          },
          searchOptions: {
            fuzzy: 0.15,
            prefix: true,
            boost: { title: 4, text: 2, titles: 1 }
          }
        },
        locales: {
          root: {
            translations: {
              button: {
                buttonText: '搜索文档与配置项',
                buttonAriaLabel: '搜索文档与配置项'
              },
              modal: {
                displayDetails: '显示详细摘要',
                resetButtonTitle: '清空查询',
                backButtonTitle: '返回',
                noResultsText: '未找到相关内容',
                footer: {
                  selectText: '跳转',
                  selectKeyAriaLabel: '回车',
                  navigateText: '切换',
                  navigateUpKeyAriaLabel: '上箭头',
                  navigateDownKeyAriaLabel: '下箭头',
                  closeText: '关闭',
                  closeKeyAriaLabel: 'ESC'
                }
              }
            }
          }
        }
      }
    }
  },

  locales: {
    root: {
      label: '简体中文',
      lang: 'zh-CN',
      title: 'Server_Qcha (Qridge) 官方文档',
      description: 'SCP: Secret Laboratory 浏览器运维面板、独立守护进程与双引擎 QQ 机器人桥接系统',
      themeConfig: {
        nav: [
          { text: '首页', link: '/' },
          { text: '快速部署', link: '/guide/quick-start' },
          {
            text: '运维与群服联动',
            items: [
              { text: '系统架构与独立守护', link: '/guide/architecture' },
              { text: 'Web 运维面板全指南', link: '/guide/web-panel' },
              { text: 'QQ 机器人与指令大全', link: '/guide/qq-bot' },
              { text: 'LabAPI 插件与 MySQL', link: '/guide/labapi-mysql' },
              { text: '轻量无插件查服版', link: '/guide/lightweight-api' }
            ]
          },
          {
            text: '配置与协议参考',
            items: [
              { text: '配置文件参考字典', link: '/reference/configuration' },
              { text: '运维 API 与通信协议', link: '/reference/protocol-and-api' },
              { text: '安全基线、构建与迁移', link: '/reference/security-and-build' },
              { text: '常见问题与排错 (FAQ)', link: '/reference/faq' },
              { text: '版本演进与升级指南', link: '/reference/releases' }
            ]
          },
          {
            text: '下载发行版',
            link: 'https://github.com/jikekei/Server_Qchat/releases'
          }
        ],
        sidebar: [
          {
            text: '入门与核心架构',
            items: [
              { text: '快速上手与全平台部署', link: '/guide/quick-start' },
              { text: '系统架构与独立守护', link: '/guide/architecture' },
              { text: '轻量无插件查服版', link: '/guide/lightweight-api' }
            ]
          },
          {
            text: '运维面板与群服联动',
            items: [
              { text: 'Web 运维面板全指南', link: '/guide/web-panel' },
              { text: 'QQ 机器人与指令大全', link: '/guide/qq-bot' },
              { text: 'LabAPI 插件与 MySQL', link: '/guide/labapi-mysql' }
            ]
          },
          {
            text: '配置、协议与安全',
            items: [
              { text: '配置文件参考字典', link: '/reference/configuration' },
              { text: '运维 API 与通信协议', link: '/reference/protocol-and-api' },
              { text: '安全基线、构建与迁移', link: '/reference/security-and-build' }
            ]
          },
          {
            text: '排错与版本演进',
            items: [
              { text: '常见问题与排错 (FAQ)', link: '/reference/faq' },
              { text: '版本演进与升级指南', link: '/reference/releases' }
            ]
          }
        ],
        outline: {
          level: [2, 3],
          label: '本页目录'
        },
        docFooter: {
          prev: '上一篇',
          next: '下一篇'
        },
        lastUpdated: {
          text: '最后更新于'
        },
        darkModeSwitchLabel: '外观主题',
        lightModeSwitchTitle: '切换到浅色模式',
        darkModeSwitchTitle: '切换到深色模式',
        sidebarMenuLabel: '文档导航',
        returnToTopLabel: '回到顶部',
        editLink: {
          pattern: 'https://github.com/jikekei/Server_Qchat/edit/main/website/:path',
          text: '在 GitHub 上改进此页'
        },
        footer: {
          message: '基于 Apache License 2.0 开源 · SCP: Secret Laboratory 现代化运维与群服桥接系统',
          copyright: 'Copyright © 2025–2026 Server_Qcha (Qridge) Contributors'
        }
      }
    },

    en: {
      label: 'English',
      lang: 'en-US',
      link: '/en/',
      title: 'Server_Qcha (Qridge) Docs',
      description: 'Browser-based operations panel, standalone daemon, and QQ bot bridge for SCP: Secret Laboratory',
      themeConfig: {
        nav: [
          { text: 'Home', link: '/en/' },
          { text: 'Quick Start', link: '/en/guide/quick-start' },
          {
            text: 'Guides',
            items: [
              { text: 'Web Panel & Daemon', link: '/en/guide/web-panel' },
              { text: 'QQ Bot Integration', link: '/en/guide/qq-bot' },
              { text: 'LabAPI Plugin & MySQL', link: '/en/guide/labapi-mysql' },
              { text: 'Lightweight API Bot', link: '/en/guide/lightweight-api' }
            ]
          },
          {
            text: 'Reference',
            items: [
              { text: 'Configuration Reference', link: '/en/reference/configuration' },
              { text: 'Security & Build', link: '/en/reference/security' },
              { text: 'FAQ & Troubleshooting', link: '/en/reference/faq' }
            ]
          },
          {
            text: 'Releases',
            link: 'https://github.com/jikekei/Server_Qchat/releases'
          }
        ],
        sidebar: {
          '/en/': [
            {
              text: 'Getting Started',
              items: [
                { text: 'Quick Start & Deployment', link: '/en/guide/quick-start' },
                { text: 'Lightweight API Bot', link: '/en/guide/lightweight-api' }
              ]
            },
            {
              text: 'Operations & Integration',
              items: [
                { text: 'Web Panel & Daemon', link: '/en/guide/web-panel' },
                { text: 'QQ Bot Integration', link: '/en/guide/qq-bot' },
                { text: 'LabAPI Plugin & MySQL', link: '/en/guide/labapi-mysql' }
              ]
            },
            {
              text: 'Reference & Maintenance',
              items: [
                { text: 'Configuration Reference', link: '/en/reference/configuration' },
                { text: 'Security & Build Guide', link: '/en/reference/security' },
                { text: 'FAQ & Troubleshooting', link: '/en/reference/faq' }
              ]
            }
          ]
        },
        outline: {
          level: [2, 3],
          label: 'On this page'
        },
        editLink: {
          pattern: 'https://github.com/jikekei/Server_Qchat/edit/main/website/:path',
          text: 'Edit this page on GitHub'
        },
        footer: {
          message: 'Released under the Apache License 2.0',
          copyright: 'Copyright © 2025–2026 Server_Qcha (Qridge) Contributors'
        }
      }
    }
  }
})
