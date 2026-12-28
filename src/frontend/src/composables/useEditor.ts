import { computed, reactive, ref, type Ref } from 'vue'
import { isDesktop, type ReaderDocument } from '../bridge'

/** 管理每个标签独立的草稿与撤销历史。未保存的修改优先于外部刷新结果。 */
export function useEditor(activePath: Ref<string>) {
  const sourceTabs = reactive(new Set<string>())
  const sourcePositions = new Map<string, number>()
  const showSource = computed(() => sourceTabs.has(activePath.value))
  type EditState = { text: string; start: number; end: number }
  type Draft = {
    preview?: string
    text: string
    original: string
    revision: string
    undo: EditState[]
    redo: EditState[]
  }
  const drafts = reactive(new Map<string, Draft>())
  const activeDraft = computed(() => drafts.get(activePath.value))
  const editor = ref<HTMLTextAreaElement>()
  const editing = computed(() => showSource.value && !!activeDraft.value)
  const isNewDocument = (path: string) => path.startsWith('draft:')
  const draftChanged = (path: string) => {
    const draft = drafts.get(path)
    return !!draft && (isNewDocument(path) || draft.text !== draft.original)
  }
  const hasUnsavedDrafts = computed(() => [...drafts.keys()].some(draftChanged))

  const beforeEdit = new WeakMap<HTMLTextAreaElement, EditState>()

  function rememberSelection(event: Event) {
    const field = event.target as HTMLTextAreaElement
    if (field.value === activeDraft.value?.text)
      beforeEdit.set(field, { text: field.value, start: field.selectionStart, end: field.selectionEnd })
  }

  function recordEdit(event: Event) {
    const field = event.target as HTMLTextAreaElement
    const draft = activeDraft.value
    if (!draft || (event as InputEvent).isComposing || field.value === draft.text) return
    const previous = beforeEdit.get(field)
    beforeEdit.delete(field)
    const caret = Math.min(field.selectionStart, draft.text.length)
    draft.undo.push(previous?.text === draft.text ? previous : { text: draft.text, start: caret, end: caret })
    // 按文档长度限制历史快照数量，避免大文件占用过多内存。
    const limit = Math.min(150, Math.floor(16000000 / Math.max(1, draft.text.length)))
    if (draft.undo.length > limit) draft.undo.splice(0, draft.undo.length - Math.max(1, limit))
    draft.redo.length = 0
    draft.text = field.value
  }

  function moveHistory(redo: boolean) {
    const draft = activeDraft.value
    const field = editor.value
    if (!draft || !field || field.readOnly) return
    const previous = (redo ? draft.redo : draft.undo).pop()
    if (!previous) return
    const destination = redo ? draft.undo : draft.redo
    destination.push({ text: draft.text, start: field.selectionStart, end: field.selectionEnd })
    draft.text = previous.text
    field.value = previous.text
    field.focus()
    field.setSelectionRange(previous.start, previous.end)
  }

  function resetDraft(document: ReaderDocument, saved?: Draft) {
    const text = document.source.replace(/\r\n?/g, '\n')
    // 保存后仅在内容一致时沿用历史，避免把旧光标位置套用到不同文本。
    const history = saved?.text === text ? saved : { undo: [], redo: [] }
    drafts.set(document.path, { text, original: text, revision: document.revision, undo: history.undo, redo: history.redo })
  }

  function syncDraft(document: ReaderDocument | undefined) {
    if (!isDesktop || !document?.canEdit || draftChanged(document.path)) return
    if (drafts.get(document.path)?.revision !== document.revision)
      resetDraft(document)
  }

  return {
    sourceTabs, sourcePositions, showSource, drafts, activeDraft, editor, editing, isNewDocument,
    draftChanged, hasUnsavedDrafts, rememberSelection, recordEdit, moveHistory, resetDraft,
    syncDraft,
  }
}
