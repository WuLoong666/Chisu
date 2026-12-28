<script setup lang="ts">
import { FileText, X } from 'lucide-vue-next'
import type { ReaderDocument } from '../bridge'

defineProps<{
  tabs: ReaderDocument[]
  activePath: string
  draftChanged: (path: string) => boolean
  isNewDocument: (path: string) => boolean
}>()
defineEmits<{ activate: [path: string]; close: [path: string] }>()

// 离场前固定标签的位置和宽度，让其余标签能同时平滑补位。
function pinClosingTab(element: Element) {
  const tab = element as HTMLElement
  tab.style.left = tab.offsetLeft + 'px'
  tab.style.width = tab.offsetWidth + 'px'
  tab.inert = true
}
</script>

<template>
  <TransitionGroup tag="div" name="tab" class="tabs" aria-label="已打开的文档" @before-leave="pinClosingTab">
    <div v-for="tab in tabs" :key="tab.path" class="tab" :class="{ active: activePath === tab.path }">
      <button class="tab-label" :title="isNewDocument(tab.path) ? '尚未保存' : tab.path" :aria-current="activePath === tab.path ? 'page' : undefined" @click="$emit('activate', tab.path)"><FileText /><span>{{ tab.name }}</span><span v-if="draftChanged(tab.path)" class="draft-dot" aria-label="有未保存的修改"></span></button>
      <button class="tab-close" :title="'关闭 ' + tab.name" :aria-label="'关闭 ' + tab.name" @click="$emit('close', tab.path)"><X /></button>
    </div>
  </TransitionGroup>
</template>
