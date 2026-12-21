<script setup lang="ts">
import { Bookmark, ChevronDown, ChevronRight, FileText, Folder } from 'lucide-vue-next'
import type { ShelfEntry } from './bridge'

defineProps<{
  entries: ShelfEntry[]
  expanded: Set<string>
  children: Record<string, ShelfEntry[]>
  bookmarks: string[]
  selected?: string
  depth?: number
}>()

const emit = defineEmits<{ select: [entry: ShelfEntry], bookmark: [path: string], menu: [event: MouseEvent, entry: ShelfEntry] }>()
function forwardMenu(event: MouseEvent, entry: ShelfEntry) {
  emit('menu', event, entry)
}
</script>

<template>
  <ul class="shelf-tree">
    <li v-for="entry in entries" :key="entry.path">
      <div class="tree-item" @contextmenu.prevent.stop="emit('menu', $event, entry)">
        <button
          class="tree-row" :class="{ selected: selected === entry.path }"
          :style="{ '--depth': depth ?? 0 }" :title="entry.name"
          :aria-expanded="entry.directory ? expanded.has(entry.path) : undefined"
          :aria-current="selected === entry.path ? 'page' : undefined"
          @click="emit('select', entry)"
        >
          <component :is="expanded.has(entry.path) ? ChevronDown : ChevronRight" v-if="entry.directory" class="chevron" />
          <span v-else class="chevron placeholder"></span>
          <component :is="entry.directory ? Folder : FileText" />
          <span>{{ entry.name }}</span>
        </button>
        <button
          v-if="!entry.directory" class="icon-button tree-bookmark"
          :aria-pressed="bookmarks.includes(entry.path)"
          :title="bookmarks.includes(entry.path) ? '取消收藏' : '收藏到珍笺'"
          :aria-label="(bookmarks.includes(entry.path) ? '取消收藏：' : '收藏到珍笺：') + entry.name"
          @click="emit('bookmark', entry.path)"
        >
          <Bookmark />
        </button>
      </div>
      <ShelfTree
        v-if="entry.directory && expanded.has(entry.path)"
        :entries="children[entry.path] ?? []" :expanded="expanded" :children="children"
        @menu="forwardMenu" :bookmarks="bookmarks" @bookmark="emit('bookmark', $event)"
        :selected="selected" :depth="(depth ?? 0) + 1" @select="emit('select', $event)"
      />
    </li>
  </ul>
</template>
