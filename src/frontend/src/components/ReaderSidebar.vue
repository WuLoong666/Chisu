<script setup lang="ts">
import { Bookmark, BookOpen, ChevronRight, Clock3, FileText, Mail, Plus, RotateCw, Search, Settings, X } from 'lucide-vue-next'
import { ref } from 'vue'
import ShelfSearch from './ShelfSearch.vue'
import type { SearchHit } from '../protocol'
const seek = ref<InstanceType<typeof ShelfSearch>>()
defineExpose({ focusSearch: () => seek.value?.focus() })
import ShelfTree from '../ShelfTree.vue'
import { isDesktop, type ShelfEntry } from '../bridge'
import type { useLibrary } from '../composables/useLibrary'

const props = defineProps<{
  library: ReturnType<typeof useLibrary>
  sidebar: boolean
  quiet: boolean
  glossarySeen: boolean
  glossaryOpen: boolean
  recent: string[]
  bookmarks: string[]
  unavailable: Map<string, number>
  activePath: string
}>()
const sidebarMode = defineModel<'library' | 'recent' | 'saved' | 'search'>('mode', { required: true })
const emit = defineEmits<{
  locate: [path: string, hit?: SearchHit]; glossary: []; appearance: []; refresh: []; folder: []; clear: []
  open: [path: string]; forget: [path: string]; menu: [event: MouseEvent, entry: ShelfEntry]
  select: [entry: ShelfEntry]; bookmark: [path: string]
}>()
const { filterOpen, filter, filtering, filteredFiles, filterShelf, rootEntries, expanded, children, fileName } = props.library
function openMenu(event: MouseEvent, entry: ShelfEntry) { emit('menu', event, entry) }
function selectEntry(entry: ShelfEntry) { emit('select', entry) }
function toggleBookmark(path: string) { emit('bookmark', path) }
</script>

<template>
  <div class="left-rail" :inert="!sidebar || quiet">
    <aside class="sidebar">
      <div class="brand"><span class="seal"><Mail /></span><span class="wordmark">尺素</span><span class="latin">CHISU</span></div>
      <button class="glossary-entry" :class="{ seen: glossarySeen && !glossaryOpen }" :aria-expanded="glossaryOpen" @click="$emit('glossary')">
        <span class="glossary-icon"><BookOpen /><span>?</span></span><span>笺语释义</span><ChevronRight class="entry-arrow" />
      </button>
      <nav class="side-nav" aria-label="阅读记录">
        <button :class="{ selected: sidebarMode === 'recent' }" @click="sidebarMode = sidebarMode === 'recent' ? 'library' : 'recent'"><Clock3 />旧笺</button>
        <button :class="{ selected: sidebarMode === 'saved' }" @click="sidebarMode = sidebarMode === 'saved' ? 'library' : 'saved'"><Bookmark />珍笺</button>
        <button v-if="isDesktop" :class="{ selected: sidebarMode === 'search' }" title="寻笺 ⇧⌘F" @click="sidebarMode = sidebarMode === 'search' ? 'library' : 'search'"><Search />寻笺</button>
      </nav>
      <ShelfSearch v-if="sidebarMode === 'search'" ref="seek" :folders="library.directories.value"
        @close="sidebarMode = 'library'" @locate="(path, hit) => emit('locate', path, hit)" />
      <div v-else class="shelf">
        <div class="shelf-heading">
          <button v-if="sidebarMode !== 'library'" class="text-button" @click="sidebarMode = 'library'">‹ 藏笺</button>
          <strong>{{ sidebarMode === 'library' ? '藏笺' : sidebarMode === 'recent' ? '旧笺' : '珍笺' }}</strong>
          <div v-if="sidebarMode === 'library'" class="shelf-actions">
            <button class="icon-button" title="筛选文件名" aria-label="筛选文件名" @click="filterOpen = !filterOpen; filter = ''; filterShelf()"><Search /></button>
            <button class="icon-button" title="刷新藏笺" aria-label="刷新藏笺" @click="$emit('refresh')"><RotateCw /></button>
            <button class="icon-button" title="添加文件夹 ⇧⌘O" aria-label="添加文件夹" :disabled="!isDesktop" @click="$emit('folder')"><Plus /></button>
          </div>
          <button v-else-if="sidebarMode === 'recent' && recent.length" class="text-button clear-recent" @click="$emit('clear')">清空</button>
        </div>
        <input v-if="sidebarMode === 'library' && filterOpen" v-model="filter" class="file-filter" placeholder="筛选文件名" aria-label="筛选文件名" @input="filterShelf">
        <div class="shelf-content">
          <template v-if="sidebarMode === 'library'">
            <p v-if="filter.trim() && (filtering || !filteredFiles.length)" class="shelf-empty">{{ filtering ? '正在查找…' : '没有匹配的文档' }}</p>
            <div v-for="path in unavailable.keys()" :key="path" class="missing-tab">
              <button :title="path" @click="$emit('open', path)">重试 · {{ fileName(path) }}</button>
              <button title="从恢复记录移除" aria-label="从恢复记录移除" @click="$emit('forget', path)"><X /></button>
            </div>
            <ShelfTree @menu="openMenu" :entries="filter.trim() ? filteredFiles : rootEntries" :expanded="expanded" :children="children" :selected="activePath" @select="selectEntry" :bookmarks="bookmarks" @bookmark="toggleBookmark" />
          </template>
          <template v-else>
            <button v-for="path in sidebarMode === 'recent' ? recent : bookmarks" :key="path" class="tree-row history-row" :class="{ selected: activePath === path }" :title="path" @click="$emit('open', path)"><FileText /><span>{{ fileName(path) }}</span></button>
            <p v-if="!(sidebarMode === 'recent' ? recent : bookmarks).length" class="shelf-empty">{{ sidebarMode === 'recent' ? '暂无阅读记录' : '还没有收藏的文档' }}</p>
          </template>
        </div>
      </div>
      <button class="sidebar-settings" @click="$emit('appearance')"><Settings />设置</button>
    </aside>
  </div>
</template>
