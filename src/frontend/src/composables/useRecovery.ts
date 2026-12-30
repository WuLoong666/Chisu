import { onBeforeUnmount, ref, watch, type Ref } from 'vue'
import { isDesktop, request } from '../bridge'
import type { DraftInfo } from '../protocol'
import type { useEditor } from './useEditor'
import type { useTabs } from './useTabs'

function identifier() {
  return Array.from(crypto.getRandomValues(new Uint8Array(16)), n => n.toString(16).padStart(2, '0')).join('')
}

export function useRecovery(
  { tabs, setTab }: ReturnType<typeof useTabs>,
  { drafts, draftChanged, isNewDocument, sourceTabs, resetDraft }: ReturnType<typeof useEditor>,
  alert: Ref<string>,
) {
  const pending = ref<DraftInfo[]>([])
  const busy = ref(false)
  const dialog = ref<HTMLDialogElement>()
  const records = new Map<string, { id: string; text: string; timer?: number; stored: boolean }>()
  const removals = new Set<Promise<void>>()

  function remove(path: string) {
    const record = records.get(path)
    if (!record) return
    clearTimeout(record.timer)
    records.delete(path)
    if (!record.stored) return
    const task = request('deleteDraft', record.id).then(() => {}, () => {
      alert.value = '续笺缓存未能清理，下次启动可能再次提示。'
    })
    removals.add(task)
    void task.finally(() => removals.delete(task))
  }

  // 每个文档独立计时。切换标签不取消其他文档尚未写入的修改。
  if (isDesktop) watch(() => [...drafts].map(([path, draft]) => ({
    path, text: draft.text, revision: draft.revision, dirty: draftChanged(path),
  })), entries => {
    const dirty = new Set(entries.filter(e => e.dirty).map(e => e.path))
    for (const path of records.keys()) if (!dirty.has(path)) remove(path)
    for (const { path, text, revision } of entries) {
      if (!dirty.has(path)) continue
      const previous = records.get(path)
      if (previous?.text === text) continue
      clearTimeout(previous?.timer)
      const record = { id: previous?.id ?? identifier(), text, stored: previous?.stored ?? false, timer: 0 }
      records.set(path, record)
      record.timer = window.setTimeout(async () => {
        const name = tabs.value.find(tab => tab.path === path)?.name
        if (!name || !draftChanged(path)) return
        record.stored = true
        try {
          await request('cacheDraft', { id: record.id, path: isNewDocument(path) ? null : path, name, revision, text })
        } catch {
          if (records.get(path) === record) alert.value = '续笺缓存写入失败，请手动保存文档。'
        }
      }, 2000)
    }
  })

  onBeforeUnmount(() => records.forEach(record => clearTimeout(record.timer)))

  async function clearForExit() {
    for (const path of records.keys()) remove(path)
    await Promise.all(removals)
  }

  async function check() {
    if (!isDesktop) return
    try {
      const { items, skipped } = await request('listDrafts')
      pending.value = items
      if (skipped) alert.value = '有 ' + skipped + ' 份续笺缓存无法读取，已保留原件。'
      if (items.length) dialog.value?.showModal()
    } catch { alert.value = '无法检查续笺缓存。' }
  }

  async function recover(id: string) {
    const { info, text } = await request('readDraft', id)
    const original = info.path
    const current = original ? await request('read', original).catch(() => null) : null
    // 不信任缓存中的文件路径。只有宿主仍授权、版本一致且没有新修改时才复用原标签。
    const reuse = current && current.canEdit && current.revision === info.revision && !draftChanged(current.path)
    const doc = reuse ? current : {
      path: 'draft:' + id, name: original ? '续笺 · ' + info.name : info.name,
      source: '', html: '', revision: '', encoding: 'utf-8', canEdit: true,
    }
    if (original && !reuse) alert.value = '原文已变化、不可用或已有修改，续笺已作为独立副本打开。'
    setTab(doc)
    sourceTabs.add(doc.path)
    resetDraft(doc)
    records.set(doc.path, { id, text, stored: true })
    drafts.get(doc.path)!.text = text
    return doc.path
  }

  async function decide(restore: boolean, activate: (path: string) => Promise<void>) {
    if (busy.value) return
    busy.value = true
    let first = ''
    try {
      for (const item of [...pending.value]) {
        try {
          if (restore) {
            const path = await recover(item.id)
            if (!first) first = path
          } else await request('deleteDraft', item.id)
          pending.value = pending.value.filter(entry => entry.id !== item.id)
        } catch { alert.value = '部分续笺处理失败，已保留，可稍后重试。' }
      }
      dialog.value?.close()
      if (first) await activate(first)
    } finally { busy.value = false }
  }
  return { pending, busy, dialog, check, decide, clearForExit }
}
