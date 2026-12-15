<script setup lang="ts">
import { computed, onMounted, ref, useId, watch } from 'vue'
import { useData } from 'vitepress'

const props = defineProps<{
  code: string
}>()

const { isDark, lang } = useData()
const rawId = useId()
const baseId = `qridge-mmd-${rawId.replace(/[^a-zA-Z0-9_-]/g, '')}`

const svgHtml = ref('')
const errorText = ref('')
const copied = ref(false)
let renderSeq = 0

const decodedSource = computed(() => {
  try {
    return decodeURIComponent(props.code).trim()
  } catch {
    return props.code.trim()
  }
})

const copyLabel = computed(() => {
  const isEn = lang.value?.startsWith('en')
  if (copied.value) return isEn ? 'Copied Mermaid' : '已复制源码'
  return isEn ? 'Copy Mermaid' : '复制图表源码'
})

async function renderDiagram() {
  if (typeof window === 'undefined') return
  const currentSeq = ++renderSeq
  errorText.value = ''

  try {
    const mermaidModule = await import('mermaid')
    const mermaid = mermaidModule.default

    const dark = isDark.value
    mermaid.initialize({
      startOnLoad: false,
      securityLevel: 'strict',
      theme: 'base',
      fontFamily:
        "'HarmonyOS Sans SC', 'PingFang SC', 'Segoe UI Variable', 'Microsoft YaHei UI', system-ui, sans-serif",
      themeVariables: dark
        ? {
            darkMode: true,
            background: '#10151E',
            primaryColor: '#16243A',
            primaryTextColor: '#E8EEF6',
            primaryBorderColor: '#3E8BFF',
            secondaryColor: '#122620',
            secondaryTextColor: '#E8EEF6',
            secondaryBorderColor: '#2FD4A0',
            tertiaryColor: '#151C27',
            tertiaryTextColor: '#C6D3E2',
            tertiaryBorderColor: '#2A3748',
            lineColor: '#6F88A6',
            textColor: '#E8EEF6',
            mainBkg: '#151F30',
            nodeBorder: '#3E8BFF',
            clusterBkg: '#0D131C',
            clusterBorder: '#263447',
            titleColor: '#E8EEF6',
            edgeLabelBackground: '#10151E',
            actorBkg: '#151F30',
            actorBorder: '#3E8BFF',
            actorTextColor: '#E8EEF6',
            signalColor: '#C6D3E2',
            signalTextColor: '#E8EEF6',
            noteBkgColor: '#17263C',
            noteTextColor: '#E8EEF6',
            noteBorderColor: '#3E8BFF'
          }
        : {
            darkMode: false,
            background: '#FFFFFF',
            primaryColor: '#EAF2FF',
            primaryTextColor: '#111927',
            primaryBorderColor: '#1B64D8',
            secondaryColor: '#E7F7F1',
            secondaryTextColor: '#111927',
            secondaryBorderColor: '#0D8A63',
            tertiaryColor: '#F3F6FA',
            tertiaryTextColor: '#1E293B',
            tertiaryBorderColor: '#94A3B8',
            lineColor: '#475569',
            textColor: '#111927',
            mainBkg: '#EEF4FF',
            nodeBorder: '#1B64D8',
            clusterBkg: '#F7F9FC',
            clusterBorder: '#CBD5E1',
            titleColor: '#111927',
            edgeLabelBackground: '#FFFFFF',
            actorBkg: '#EEF4FF',
            actorBorder: '#1B64D8',
            actorTextColor: '#111927',
            signalColor: '#334155',
            signalTextColor: '#111927',
            noteBkgColor: '#EFF6FF',
            noteTextColor: '#111927',
            noteBorderColor: '#1B64D8'
          }
    })

    const uniqueRenderId = `${baseId}-${currentSeq}`
    const { svg } = await mermaid.render(uniqueRenderId, decodedSource.value)
    if (currentSeq === renderSeq) {
      svgHtml.value = svg
    }
  } catch (err) {
    if (currentSeq === renderSeq) {
      errorText.value = err instanceof Error ? err.message : String(err)
    }
  }
}

async function copySource() {
  if (typeof navigator === 'undefined' || !navigator.clipboard) return
  await navigator.clipboard.writeText(decodedSource.value)
  copied.value = true
  setTimeout(() => {
    copied.value = false
  }, 1800)
}

onMounted(() => {
  renderDiagram()
})

watch(
  () => [isDark.value, props.code],
  () => {
    renderDiagram()
  }
)
</script>

<template>
  <figure class="qridge-mermaid-card" role="group" aria-label="Architecture diagram">
    <div class="qridge-mermaid-toolbar">
      <span class="qridge-mermaid-tag">Diagram</span>
      <button type="button" class="qridge-mermaid-copy" @click="copySource">
        {{ copyLabel }}
      </button>
    </div>

    <div v-if="svgHtml" class="qridge-mermaid-canvas" v-html="svgHtml" />
    <pre v-else-if="errorText" class="qridge-mermaid-fallback"><code>{{ decodedSource }}</code></pre>
    <div v-else class="qridge-mermaid-loading">Rendering diagram…</div>
  </figure>
</template>
