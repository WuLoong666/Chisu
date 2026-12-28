<script setup lang="ts">
import type { Ref } from 'vue'
import type { ReaderDocument, ShelfEntry } from '../bridge'

type DialogRef = Ref<HTMLDialogElement | undefined>
const props = defineProps<{
  handles: { settingsDialog: DialogRef; trashDialog: DialogRef; closeDialog: DialogRef }
  exitBusy: boolean
  deleting: boolean
  trashTarget?: ShelfEntry
  closeRequest?: { paths: string[]; exit: boolean }
  tabs: ReaderDocument[]
  savingPath: string
  resolvingClose: boolean
}>()
// 保留原生 dialog 引用，供退出流程和快捷键判断当前模态状态。
const { settingsDialog, trashDialog } = props.handles
defineEmits<{
  exit: [skipSettings: boolean]
  trash: []
  cancelClose: []
  resolveClose: [save: boolean]
}>()
</script>

<template>
  <dialog ref="settingsDialog" class="close-dialog">
    <h2>设置未能保存</h2>
    <p>退出后可能无法恢复最新的收藏和阅读位置。</p>
    <div class="close-actions">
      <button :disabled="exitBusy" @click="settingsDialog?.close()">取消</button>
      <button :disabled="exitBusy" @click="$emit('exit', true)">仍然退出</button>
      <button :disabled="exitBusy" @click="$emit('exit', false)">重试</button>
    </div>
  </dialog>
  <dialog ref="trashDialog" class="close-dialog" @cancel="deleting && $event.preventDefault()" @contextmenu.prevent.stop>
    <template v-if="trashTarget">
      <h2>将「{{ trashTarget.name }}」移到废纸篓？</h2>
      <p>{{ trashTarget.path }}</p>
      <p v-if="trashTarget.directory">整个文件夹及其中的所有内容都会一起移动，包括藏笺里未显示的文件。</p>
      <div class="close-actions">
        <button autofocus :disabled="deleting" @click="trashDialog?.close()">取消</button>
        <button class="save-source" :disabled="deleting" @click="$emit('trash')">移到废纸篓</button>
      </div>
    </template>
  </dialog>
  <dialog :ref="handles.closeDialog" class="close-dialog" aria-labelledby="close-title" @cancel.prevent="$emit('cancelClose')">
    <template v-if="closeRequest">
      <h2 id="close-title">要保存文档吗？</h2>
      <p>{{ closeRequest.paths.length === 1
        ? '「' + tabs.find(tab => tab.path === closeRequest?.paths[0])?.name + '」尚未保存。'
        : '还有 ' + closeRequest.paths.length + ' 份文档尚未保存。' }}</p>
      <div class="close-actions">
        <button autofocus :disabled="resolvingClose" @click="$emit('cancelClose')">取消</button>
        <button :disabled="resolvingClose || !!savingPath" @click="$emit('resolveClose', false)">不保存</button>
        <button class="save-source" :disabled="resolvingClose || !!savingPath" @click="$emit('resolveClose', true)">{{ closeRequest.paths.length === 1 ? '保存' : '全部保存' }}</button>
      </div>
    </template>
  </dialog>
</template>
