import { onBeforeUnmount, reactive, ref, watch, type Ref } from 'vue'
import { request, type Preferences, type ReaderDocument, type Startup } from '../bridge'
import { errorText } from '../errors'
import type { useTabs } from './useTabs'
import type { useEditor } from './useEditor'
import type { useLibrary } from './useLibrary'

/** 恢复阅读会话，并保存已授权的路径、界面偏好和阅读位置。 */
export function useSession(
  { tabs, activePath, unavailable, setTab }: ReturnType<typeof useTabs>,
  { sourceTabs, sourcePositions, showSource, isNewDocument }: ReturnType<typeof useEditor>,
  { directories, fileName }: ReturnType<typeof useLibrary>,
  alert: Ref<string>,
) {
  const preferences = reactive<Preferences>({
    poetry: true, theme: 'paper', fontSize: 18, width: 900, outline: true, glossarySeen: false, bookmarks: [], positions: {},
  })
  const recent = ref<string[]>([])
  const loaded = ref(false)
  let saveTimer = 0
  function persist() {
    if (!loaded.value) return
    clearTimeout(saveTimer)
    saveTimer = window.setTimeout(saveSettings, 225)
  }

  let settingsBlocked = false
  function sessionPaths() {
    return tabs.value.map(tab => tab.path).filter(path => !isNewDocument(path))
  }

  // 关闭后台标签或最后一个标签也要立即保存，不能只监听活动路径。
  watch([sessionPaths, activePath, showSource], () => {
    if (loaded.value) saveSettings()
  }, { flush: 'post' })

  async function saveSettings() {
    if (!loaded.value || settingsBlocked) return true
    clearTimeout(saveTimer)
    const paths = sessionPaths()
    for (const [path, index] of unavailable) {
      if (!paths.includes(path)) paths.splice(index, 0, path)
    }
    const session = {
      paths,
      active: paths.includes(activePath.value) ? activePath.value : paths[0] ?? '',
      sourcePaths: paths.filter(path => sourceTabs.has(path)),
      sourcePositions: Object.fromEntries(paths.map(path => [path, sourcePositions.get(path) ?? 0])),
    }
    // 恢复收藏和打开的标签也需要读取授权，因此授权集合可能大于旧笺列表。
    const authorized = Array.from(new Set([...recent.value, ...preferences.bookmarks, ...paths]))
    return request('save', {
      folders: directories.value, recent: authorized,
      preferences: { ...preferences, session, positions: Object.fromEntries(
        authorized.filter(path => path in preferences.positions).map(path => [path, preferences.positions[path]]),
      ), history: recent.value },
    }).then(() => true, error => {
      alert.value = '设置未保存。' + errorText(error)
      return false
    })
  }

  function forgetUnavailable(path: string) {
    unavailable.delete(path)
    sourceTabs.delete(path)
    sourcePositions.delete(path)
    saveSettings()
  }

  function restorePreferences(startup: Startup) {
    const saved = startup.settings.preferences
    settingsBlocked = !!startup.settingsBlocked
    Object.assign(preferences, saved)
    preferences.bookmarks ??= []
    preferences.positions ??= {}
    recent.value = saved?.history ?? startup.settings.recent ?? []
  }

  async function restoreTabs(startup: Startup) {
    const session = startup.settings.preferences?.session
    const paths = session?.paths ?? (startup.startDocuments.length ? [] : [startup.samplePath, startup.notesPath])
    // 优先复用系统本次传入的文档，避免恢复会话时重复读取。
    const incoming = new Map(startup.startDocuments.map(doc => [doc.path, doc]))
    const missing: string[] = []
    const sourcePaths = new Set(session?.sourcePaths ?? [])
    for (const [index, path] of [...new Set(paths)].entries()) {
      if (!path) continue
      if (sourcePaths.has(path) && !incoming.has(path)) sourceTabs.add(path)
      sourcePositions.set(path, session?.sourcePositions?.[path] ?? 0)
      let doc: ReaderDocument
      try {
        const opened = incoming.get(path) ?? await request('read', path)
        if (!opened) throw new Error('文档不可用。')
        doc = opened
      } catch {
        missing.push(fileName(path))
        if (session) unavailable.set(path, index)
        continue
      }
      setTab(doc)
    }
    return { session, missing }
  }

  onBeforeUnmount(() => clearTimeout(saveTimer))

  return { preferences, recent, loaded, persist, saveSettings, forgetUnavailable, restorePreferences, restoreTabs }
}
