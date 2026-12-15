import DefaultTheme from 'vitepress/theme'
import type { Theme } from 'vitepress'
import { nextTick } from 'vue'
import MermaidDiagram from './MermaidDiagram.vue'
import QridgeLanding from './QridgeLanding.vue'
import './custom.css'

function enhanceDocTables() {
  if (typeof document === 'undefined') return
  const lang = document.documentElement.lang || 'zh-CN'
  const defaultLabel = lang.startsWith('en')
    ? 'Scrollable data table'
    : '可横向滚动的数据表格'

  const tables = document.querySelectorAll<HTMLTableElement>('.vp-doc table')
  tables.forEach((table, index) => {
    if (table.parentElement?.classList.contains('qridge-table-region')) return

    const prevHeading = findNearestHeadingText(table)
    const wrapper = document.createElement('div')
    wrapper.className = 'qridge-table-region'
    wrapper.tabIndex = 0
    wrapper.setAttribute('role', 'region')
    wrapper.setAttribute(
      'aria-label',
      prevHeading ? `${prevHeading} (${index + 1})` : `${defaultLabel} ${index + 1}`
    )

    table.parentNode?.insertBefore(wrapper, table)
    wrapper.appendChild(table)
  })
}

function findNearestHeadingText(el: HTMLElement): string {
  let cursor: Element | null = el.previousElementSibling
  while (cursor) {
    if (/^H[1-6]$/.test(cursor.tagName)) {
      return (cursor.textContent || '').replace(/#/g, '').trim()
    }
    cursor = cursor.previousElementSibling
  }
  return ''
}

export default {
  extends: DefaultTheme,
  enhanceApp({ app, router }) {
    app.component('MermaidDiagram', MermaidDiagram)
    app.component('QridgeLanding', QridgeLanding)

    if (typeof window !== 'undefined') {
      router.onAfterRouteChanged = () => {
        nextTick(() => {
          enhanceDocTables()
        })
      }
      window.addEventListener('DOMContentLoaded', () => {
        enhanceDocTables()
      })
      setTimeout(enhanceDocTables, 120)
    }
  }
} satisfies Theme
