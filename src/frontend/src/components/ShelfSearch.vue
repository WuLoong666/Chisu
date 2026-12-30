<script setup lang="ts">
import { nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { X } from 'lucide-vue-next'
import { request } from '../bridge'
import type { SearchHit, SearchPage } from '../protocol'
import { errorText } from '../errors'

const props = defineProps<{ folders: string[] }>()
defineEmits<{ close: []; locate: [path: string, hit?: SearchHit] }>()
const query = ref('')
const input = ref<HTMLInputElement>()
const page = ref<SearchPage>()
const error = ref('')
const busy = ref(false)
let generation = 0
let timer = 0
function splitName(name: string) {
  const term = query.value.trim()
  const start = name.toLowerCase().indexOf(term.toLowerCase())
  return start < 0 ? [name] : [name.slice(0, start), name.slice(start, start + term.length), name.slice(start + term.length)]
}
function focus() { input.value?.focus(); input.value?.select() }
defineExpose({ focus })
onMounted(() => nextTick(focus))

function stop() {
  generation++
  clearTimeout(timer)
  if (busy.value) void request('cancelSearch').catch(() => {})
  busy.value = false
}
onBeforeUnmount(stop)
function search() {
  stop()
  const run = generation
  page.value = undefined
  error.value = ''
  const term = query.value.trim()
  if (!term) return
  busy.value = true
  timer = window.setTimeout(async () => {
    try {
      const id = await request('searchShelf', { term, folders: [...props.folders] })
      while (run === generation) {
        const result = await request('searchPage', id)
        if (run !== generation) return
        if (result) { page.value = result; return }
        await new Promise(resolve => window.setTimeout(resolve, 100))
      }
    } catch (e) {
      if (run === generation) error.value = errorText(e)
    } finally {
      if (run === generation) busy.value = false
    }
  }, 250)
}
watch([query, () => props.folders], search, { deep: true })
</script>

<template>
  <section class="shelf seek" aria-label="寻笺">
    <div class="shelf-heading">
      <strong>寻笺</strong>
      <button class="icon-button" aria-label="退出寻笺" @click="$emit('close')"><X /></button>
    </div>
    <input ref="input" v-model="query" type="search" class="file-filter" maxlength="128"
      aria-label="搜索整个藏笺" placeholder="搜索文件名、标题和正文" @keydown.enter.prevent="search">
    <div class="seek-summary" role="status">
      <template v-if="busy">正在检索…</template>
      <template v-else-if="error">{{ error }}</template>
      <template v-else-if="page">
        {{ page.groups.length ? '找到 ' + page.groups.length + ' 篇文档' : '未找到匹配内容' }}
        <span v-if="page.limited"> · 已达 300 条上限</span>
        <span v-if="page.skipped"> · 跳过 {{ page.skipped }} 项</span>
      </template>
      <template v-else>检索藏笺中已保存的文档</template>
    </div>
    <div class="shelf-content">
      <section v-for="group in page?.groups" :key="group.path" class="seek-group">
        <button class="seek-file" :title="group.path" @click="$emit('locate', group.path)">
          <template v-if="group.nameMatch"><template v-for="(part, i) in splitName(group.name)" :key="i"><mark v-if="i === 1">{{ part }}</mark><template v-else>{{ part }}</template></template></template>
          <template v-else>{{ group.name }}</template>
        </button>
        <small :title="group.path">{{ group.path.split('/').slice(-2, -1).join('') }}</small>
        <button v-for="hit in group.hits" :key="hit.line" class="seek-hit" @click="$emit('locate', group.path, hit)">
          <span>{{ hit.line + 1 }}</span>
          <div>{{ hit.before }}<mark>{{ hit.match }}</mark>{{ hit.after }}</div>
        </button>
      </section>
    </div>
  </section>
</template>
