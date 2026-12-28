import { nextTick, ref, type Ref } from 'vue'
import { request } from '../bridge'
import { mapPosition } from '../readingPosition'
import { errorText } from '../errors'
import { useReader } from './useReader'
import { useSearch } from './useSearch'
import type { useSession } from './useSession'
import type { useTabs } from './useTabs'
import type { useEditor } from './useEditor'

/** 协调原文与预览的切换、滚动位置恢复和磁盘更新。 */
export function useReadingView(
  { activePath, active, setTab }: ReturnType<typeof useTabs>,
  { sourceTabs, sourcePositions, editor, showSource, activeDraft, draftChanged,
    syncDraft, isNewDocument }: ReturnType<typeof useEditor>,
  { preferences, persist }: ReturnType<typeof useSession>,
  alert: Ref<string>,
) {
  const reader = ref<HTMLElement>()
  const article = ref<HTMLElement>()
  const {
    headings, currentHeading, progress, formatDocument, updateScroll, jump,
  } = useReader(article, reader, editor, active)
  const {
    searchInput, searchOpen, searchTerm, searchMatches, matchIndex, showSearch, closeSearch,
    buildSearch, moveMatch,
  } = useSearch(article)
  const updateError = ref('')
  const refreshing = ref(false)
  const scrollPosition = () => editor.value?.scrollTop ?? reader.value?.scrollTop ?? 0

  function rememberPosition() {
    const path = activePath.value
    if (!path) return
    if (showSource.value)
      sourcePositions.set(path, scrollPosition())
    else if (!isNewDocument(path))
      preferences.positions[path] = scrollPosition()
  }

  function restoreView() {
    formatDocument()
    const path = activePath.value
    const position = showSource.value ? sourcePositions.get(path) : preferences.positions[path]
    const viewport = editor.value ?? reader.value
    viewport?.scrollTo({ top: position ?? 0, left: 0 })
    updateScroll()
    buildSearch()
  }

  const rendering = ref(false)

  async function toggleSource() {
    const path = activePath.value
    const doc = active.value
    if (!doc || rendering.value) return
    const draft = activeDraft.value
    if (showSource.value && draft && draftChanged(path)) {
      const text = draft.text
      rendering.value = true
      try {
        const html = await request('previewDraft', { path: isNewDocument(path) ? null : path, source: text })
        // 预览可能晚于切换标签或下一次编辑返回，只接受当前草稿的结果。
        if (active.value !== doc || draft !== activeDraft.value || draft.text !== text) return
        draft.preview = html
      } catch (error) {
        alert.value = errorText(error)
        return
      } finally {
        rendering.value = false
      }
    } else if (showSource.value && draft) {
      draft.preview = undefined
    }
    rememberPosition()
    const text = draft?.text ?? doc.source.replace(/\r\n?/g, '\n')
    const from = editor.value ?? reader.value
    const content = editor.value ?? article.value
    const line = from && content && from.scrollTop > 0 ? mapPosition(from, content, text) : 0
    if (showSource.value) {
      sourceTabs.delete(path)
    } else {
      sourceTabs.add(path)
      syncDraft(doc)
      closeSearch()
    }
    await nextTick()
    if (activePath.value !== path) return
    formatDocument()
    if (editor.value) {
      const rows = text.split('\n')
      const index = Math.min(Math.floor(line), rows.length - 1)
      const start = rows.slice(0, index).join('\n').length + (index ? 1 : 0)
      const caret = start + Math.floor((line - index) * rows[index].length)
      editor.value.setSelectionRange(caret, caret)
      editor.value.focus({ preventScroll: true })
    }
    const to = editor.value ?? reader.value
    const target = editor.value ?? article.value
    if (to && target) {
      to.scrollTop = line ? mapPosition(to, target, text, line) : 0
      rememberPosition()
      updateScroll()
      persist()
    }
  }

  function onScroll() {
    updateScroll()
    rememberPosition()
    persist()
  }

  async function refreshDocument() {
    const current = active.value
    if (!current || isNewDocument(current.path) || refreshing.value) return
    refreshing.value = true
    try {
      const updated = await request('refresh', { path: current.path, revision: current.revision })
      if (active.value !== current) return
      updateError.value = ''
      if (!updated) return

      const section = currentHeading.value
      const oldTop = scrollPosition()
      // 外部更新可能改变上方内容高度，用当前章节的位移补偿滚动位置。
      const oldSection = document.getElementById(section)?.getBoundingClientRect().top
      setTab(updated)
      if (showSource.value) syncDraft(updated)
      await nextTick()
      if (active.value?.path !== current.path) return
      formatDocument()
      const newSection = document.getElementById(section)?.getBoundingClientRect().top
      reader.value?.scrollTo({ top: oldTop + (oldSection !== undefined && newSection !== undefined ? newSection - oldSection : 0) })
      updateScroll()
      if (searchTerm.value) buildSearch()
    } catch (error) {
      if (active.value?.path === current.path)
        updateError.value = errorText(error) + ' 已保留上次读取的正文。'
    } finally {
      refreshing.value = false
    }
  }


  return {
    reader, article, headings, currentHeading, progress, updateScroll, jump, searchInput, searchOpen,
    searchTerm, searchMatches, matchIndex, showSearch, closeSearch, buildSearch, moveMatch, updateError, rendering,
    rememberPosition, restoreView, onScroll, toggleSource, refreshDocument,
  }
}
