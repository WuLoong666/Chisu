<script setup lang="ts">
import { Bookmark } from 'lucide-vue-next'
import type { ReaderDocument } from '../bridge'
import { jianyu } from '../jianyu'

defineProps<{
  active?: ReaderDocument
  unsaved: boolean
  progress: number
  isBookmarked: boolean
  verseNotice?: 'open' | 'bookmark' | 'import'
  hideNotice: boolean
}>()
defineEmits<{ bookmark: [] }>()
</script>

<template>
  <footer class="statusbar">
    <div v-if="verseNotice && !hideNotice" :key="verseNotice"
      class="verse-notice" :class="{ floating: verseNotice !== 'open', collected: verseNotice === 'bookmark' }" role="status">
      <strong v-if="verseNotice === 'bookmark'">已收入珍笺</strong>
      <strong v-if="verseNotice === 'import'">已添加到藏笺</strong>
      {{ jianyu[verseNotice].verse }}
    </div>
    <span class="status-name" :title="unsaved ? '尚未保存' : active?.path">{{ active?.name ?? '' }}</span>
    <template v-if="active">
      <button v-if="!unsaved" class="icon-button bookmark-button" :class="{ pressed: isBookmarked }" :aria-pressed="isBookmarked" :aria-label="isBookmarked ? '取消收藏' : '收藏当前文档'" :title="isBookmarked ? '取消收藏' : '收藏当前文档'" @click="$emit('bookmark')"><Bookmark /></button>
      <span>{{ active.encoding.toUpperCase() }}</span><span class="progress">{{ progress }}%</span>
    </template>
  </footer>
</template>
