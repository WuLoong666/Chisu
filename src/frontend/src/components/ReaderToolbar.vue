<script setup lang="ts">
import {
  BookOpen, CircleHelp, FilePenLine, FilePlus2, FileText, FolderOpen, Maximize,
  Minimize, Palette, PanelLeft, PanelRight, Search,
} from 'lucide-vue-next'
import { isDesktop, type ReaderDocument } from '../bridge'

defineProps<{
  sidebar: boolean
  quiet: boolean
  busy: boolean
  loaded: boolean
  active?: ReaderDocument
  editing: boolean
  showSource: boolean
  rendering: boolean
  showSyntax: boolean
  showOutline: boolean
  appearance: boolean
  defaultHint: string
  defaultHandler: number | null
  defaultPending: boolean
}>()
defineEmits<{
  sidebar: []; open: []; new: []; quiet: []; search: []; source: []
  syntax: []; default: []; appearance: []; outline: []
}>()
</script>

<template>
  <header class="topbar">
    <div class="bar-left">
      <button class="icon-button" :class="{ pressed: sidebar && !quiet }" :aria-label="sidebar ? '收起藏笺' : '显示藏笺'" :aria-pressed="sidebar && !quiet" @click="$emit('sidebar')"><PanelLeft /></button>
      <button class="icon-button" aria-label="打开文档 ⌘O" :disabled="!isDesktop || busy" @click="$emit('open')"><FolderOpen /></button>
      <button class="icon-button" aria-label="新建空白文档 ⌘N" :disabled="!isDesktop || !loaded" @click="$emit('new')"><FilePlus2 /></button>
    </div>
    <slot />
    <div class="toolbar">
      <button v-if="quiet" class="icon-button" aria-label="退出静阅" @click="$emit('quiet')"><Minimize /></button>
      <template v-else>
        <button class="icon-button" aria-label="搜索文档内容 ⌘F" :disabled="!active || editing" @click="$emit('search')"><Search /></button>
        <button class="icon-button" type="button" :aria-label="showSource ? '返回排版视图' : '编辑 Markdown 原文'" :aria-pressed="showSource"
          :disabled="typeof active?.source !== 'string' || rendering" @click="$emit('source')"><BookOpen v-if="showSource" /><FilePenLine v-else /></button>
        <button class="icon-button" :aria-label="showSyntax ? '收起 Markdown 语法说明' : '查看 Markdown 语法说明'"
          :aria-expanded="showSyntax" @click="$emit('syntax')"><CircleHelp /></button>
        <button v-if="isDesktop" class="icon-button default-toggle" type="button" role="switch"
          :aria-label="defaultHint" :aria-checked="defaultHandler === 1"
          :disabled="defaultPending || defaultHandler === null || defaultHandler < 0"
          @click="$emit('default')">
          <FileText /><span class="handler-switch" aria-hidden="true"></span>
        </button>
        <button class="icon-button" aria-label="笺衣 · 调整排版与主题" :aria-expanded="appearance" @click="$emit('appearance')"><Palette /></button>
        <button class="icon-button" aria-label="进入静阅，隐藏侧栏" :disabled="!active" @click="$emit('quiet')"><Maximize /></button>
        <button class="icon-button outline-toggle" :aria-label="showOutline ? '收起篇目' : '显示篇目目录'" :aria-pressed="showOutline" :disabled="showSource" @click="$emit('outline')"><PanelRight /></button>
      </template>
    </div>
  </header>
</template>
