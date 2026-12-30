import { ref, nextTick, onBeforeUnmount, type Ref } from 'vue'
import { isDesktop, request, subscribe, type ReaderDocument } from '../bridge'
import { errorText } from '../errors'
import type { useTabs } from './useTabs'
import type { useEditor } from './useEditor'
import type { useLibrary } from './useLibrary'
import type { useSession } from './useSession'
import type { useJianyu } from './useJianyu'

interface DocumentView {
  sidebar: Ref<boolean>
  quiet: Ref<boolean>
  alert: Ref<string>
  updateError: Ref<string>
  rememberPosition(): void
  restoreView(): void
  closeSearch(): void
  clearForExit(): Promise<void>
}

/** 协调文档打开、保存、关闭与退出。保存失败或取消时保留草稿。 */
export function useDocuments(
  { tabs, activePath, active, setTab }: ReturnType<typeof useTabs>,
  { sourceTabs, sourcePositions, drafts, editor, editing, showSource, syncDraft,
    draftChanged, isNewDocument, resetDraft }: ReturnType<typeof useEditor>,
  { directories }: ReturnType<typeof useLibrary>,
  { recent, loaded, persist, saveSettings }: ReturnType<typeof useSession>,
  { showVerse, clearVerse }: ReturnType<typeof useJianyu>,
  { sidebar, quiet, alert, updateError, rememberPosition, restoreView, closeSearch, clearForExit }: DocumentView,
) {
  const savingPath = ref('')
  const discardPath = ref('')
  const closeDialog = ref<HTMLDialogElement>()
  const closeRequest = ref<{ paths: string[]; exit: boolean }>()
  const resolvingClose = ref(false)
  const busy = ref(false)
  let activation = 0
  let blankCount = 0

  const exitBusy = ref(false)
  const settingsDialog = ref<HTMLDialogElement>()

  async function finishExit(skipSettings = false) {
    if (exitBusy.value) return
    exitBusy.value = true
    try {
      rememberPosition()
      if (!skipSettings && !await saveSettings()) {
        if (!settingsDialog.value?.open) settingsDialog.value?.showModal()
        return
      }
      await clearForExit()
      await request('confirmExit')
    } catch (error) {
      alert.value = errorText(error)
    } finally {
      exitBusy.value = false
    }
  }

  async function perform(action: () => Promise<void>) {
    alert.value = ''
    try { await action() }
    catch (error) { alert.value = errorText(error) }
  }

  async function chooseFiles() {
    if (busy.value) return
    busy.value = true
    try {
      await perform(async () => {
        const documents = await request('chooseFiles')
        if (documents.length)
          await openBatch(documents, !documents.some(document => directories.value.some(folder =>
            document.path.startsWith(folder + '/'))))
      })
    } finally {
      busy.value = false
    }
  }

  async function openBatch(documents: ReaderDocument[], quick: boolean) {
    const added = documents.some(doc => !tabs.value.some(tab => tab.path === doc.path))
    for (const document of documents)
      setTab(document)
    if (documents.length) {
      if (quick) sidebar.value = false
      await activate(documents[0].path)
      if (added) showVerse('open')
    }
  }

  async function openPath(path: string) {
    await perform(async () => {
      const document = tabs.value.find(tab => tab.path === path) ?? await request('read', path)
      if (document) {
        await openBatch([document], false)
      }
    })
  }

  async function newDocument() {
    if (!isDesktop || !loaded.value) return
    const number = ++blankCount
    const path = 'draft:' + number
    const name = number === 1 ? '未命名.md' : '未命名 ' + number + '.md'
    setTab({ path, name, html: '', source: '', canEdit: true, revision: '', encoding: 'utf-8' })
    sourceTabs.add(path)
    quiet.value = false
    await activate(path, false)
    editor.value?.focus()
  }

  async function activate(path: string, track = true) {
    // 快速切换时，仅最后一次激活负责恢复视图和更新文件监听。
    const generation = ++activation
    if (activePath.value !== path) {
      rememberPosition()
      clearVerse()
    }
    activePath.value = path
    if (showSource.value) {
      syncDraft(active.value)
      if (editing.value) closeSearch()
    }
    updateError.value = ''
    if (path && track && !isNewDocument(path))
      recent.value = [path, ...recent.value.filter(item => item !== path)].slice(0, 40)
    await nextTick()
    if (generation !== activation) return
    restoreView()
    if (isDesktop)
      void request('watch', path && !isNewDocument(path) ? path : null).catch(error => { updateError.value = errorText(error) })
    persist()
  }

  async function closeTab(path: string) {
    if (path === savingPath.value) return
    if (draftChanged(path)) {
      askToClose([path], false)
      return
    }
    await removeTab(path)
  }

  async function removeTab(path: string) {
    const index = tabs.value.findIndex(tab => tab.path === path)
    if (index === -1) return
    tabs.value.splice(index, 1)
    if (path === activePath.value)
      await activate(tabs.value[Math.min(index, tabs.value.length - 1)]?.path ?? '', false)
    sourceTabs.delete(path)
    sourcePositions.delete(path)
    drafts.delete(path)
    if (discardPath.value === path) discardPath.value = ''
  }

  async function askToClose(paths: string[], exit: boolean) {
    if (closeRequest.value || !paths.length) return
    closeRequest.value = { paths, exit }
    await nextTick()
    closeDialog.value?.showModal()
  }

  function cancelClose() {
    if (resolvingClose.value) return
    closeDialog.value?.close()
    closeRequest.value = undefined
  }

  async function resolveClose(save: boolean) {
    const decision = closeRequest.value
    if (!decision || resolvingClose.value || savingPath.value) return
    resolvingClose.value = true
    let target = decision.paths[0]
    try {
      if (save) {
        for (const path of decision.paths) {
          const savedPath = await saveSource(path)
          // 取消另存或写入失败时终止关闭流程，尚未保存的草稿继续保留。
          if (!savedPath) return
          if (path === target) target = savedPath
        }
      }
      if (decision.exit) {
        await finishExit()
      } else {
        await removeTab(target)
      }
    } catch (error) {
      alert.value = errorText(error)
    } finally {
      resolvingClose.value = false
      cancelClose()
    }
  }

  async function discardDraft(path: string) {
    discardPath.value = ''
    const draft = drafts.get(path)
    const originalText = draft?.text
    await perform(async () => {
      const document = await request('read', path)
      if (!document || !draft || drafts.get(path) !== draft || draft.text !== originalText) return
      setTab(document)
      resetDraft(document)
      await nextTick()
      if (path === activePath.value) restoreView()
    })
  }

  async function saveSource(path = activePath.value): Promise<string | null> {
    const draft = drafts.get(path)
    if (!draft || !draftChanged(path)) return path
    if (savingPath.value) return null
    savingPath.value = path
    alert.value = ''
    try {
      if (isNewDocument(path)) {
        const openPaths = tabs.value.map(tab => tab.path).filter(path => !isNewDocument(path))
        const document = await request('chooseSaveDocument', { source: draft.text, openPaths })
        if (!document) return null
        const index = tabs.value.findIndex(tab => tab.path === path)
        // 文件选择期间可能收到 Finder 打开事件。不得覆盖已占用路径的草稿。
        if (index < 0 || drafts.get(path) !== draft || tabs.value.some(tab => tab.path === document.path)) {
          alert.value = '文件已写入，但标签状态已变化。请核对磁盘文件，当前草稿未被替换。'
          return null
        }
        tabs.value.splice(index, 1, document)
        if (sourceTabs.has(path)) sourceTabs.add(document.path)
        sourceTabs.delete(path)
        sourcePositions.delete(path)
        resetDraft(document, draft)
        drafts.delete(path)
        if (activePath.value === path) {
          await activate(document.path)
          if (!closeRequest.value) editor.value?.focus()
        } else {
          recent.value = [document.path, ...recent.value.filter(item => item !== document.path)].slice(0, 40)
          persist()
        }
        return document.path
      }

      const document = await request('saveDocument', { path, revision: draft.revision, source: draft.text })
      setTab(document)
      resetDraft(document, draft)
      if (activePath.value === path) {
        updateError.value = ''
        await nextTick()
        restoreView()
      }
      return document.path
    } catch (error) {
      alert.value = errorText(error)
      return null
    } finally {
      savingPath.value = ''
    }
  }

  const stopListening = subscribe(message => {
    if (message.eventName === 'exitRequested') {
      if (exitBusy.value || settingsDialog.value?.open || closeRequest.value) return
      const dirty = tabs.value.filter(tab => draftChanged(tab.path)).map(tab => tab.path)
      if (dirty.length) void askToClose(dirty, true)
      else void finishExit()
    }
    if (message.eventName === 'open' && message.documents?.length)
      void openBatch(message.documents, !message.documents.some(document => directories.value.some(folder =>
        document.path.startsWith(folder + '/'))))
    if (message.eventName === 'notice' && message.text) alert.value = message.text
  })

  onBeforeUnmount(stopListening)

  return {
    savingPath, discardPath, closeDialog, closeRequest, resolvingClose, busy, exitBusy, settingsDialog,
    finishExit, perform, chooseFiles, openBatch, openPath, newDocument, activate, closeTab, removeTab,
    cancelClose, resolveClose, discardDraft, saveSource,
  }
}
