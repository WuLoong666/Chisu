import { computed, ref, type Ref } from 'vue'
import { isDesktop, request, type ShelfEntry } from '../bridge'
import type { useDocuments } from './useDocuments'
import type { useSession } from './useSession'
import type { useJianyu } from './useJianyu'
import type { useTabs } from './useTabs'
import type { useEditor } from './useEditor'
import type { useLibrary } from './useLibrary'

/** 处理藏笺菜单、收藏和删除操作，保持文件树与已打开的标签同步。 */
export function useShelfActions(
  { tabs, active, activePath, unavailable }: ReturnType<typeof useTabs>,
  { isNewDocument, draftChanged, editor, moveHistory }: ReturnType<typeof useEditor>,
  { preferences, recent, saveSettings, persist }: ReturnType<typeof useSession>,
  { rootEntries, directories, children, expanded, addFolder, expandFolder, filterShelf }: ReturnType<typeof useLibrary>,
  { perform, openPath, removeTab, savingPath }: ReturnType<typeof useDocuments>,
  { showVerse, clearVerse }: ReturnType<typeof useJianyu>,
  { sidebar, article, dismissPopover }: {
    sidebar: Ref<boolean>
    article: Ref<HTMLElement | undefined>
    dismissPopover(): void
  },
) {
  const isBookmarked = computed(() => !!active.value && preferences.bookmarks.includes(active.value.path))
  const sidebarMode = ref<'library' | 'recent' | 'saved' | 'search'>('library')
  type MenuAction = { label: string; run: () => void; danger?: boolean }
  const contextMenu = ref<{ x: number; y: number; items: MenuAction[] }>()
  const trashDialog = ref<HTMLDialogElement>()
  const trashTarget = ref<ShelfEntry>()
  const deleting = ref(false)
  function openMenu(event: MouseEvent, entry?: ShelfEntry) {
    dismissPopover()
    const items: MenuAction[] = []
    if (entry) {
      const label = entry.directory ? (expanded.has(entry.path) ? '收起文件夹' : '展开文件夹') : '打开文档'
      items.push({ label, run: () => selectEntry(entry) })
      if (!entry.directory)
        items.push({ label: preferences.bookmarks.includes(entry.path) ? '取消收藏' : '收藏到珍笺', run: () => toggleBookmark(entry.path) })
      if (directories.value.includes(entry.path))
        items.push({ label: '从藏笺移除', run: () => removeFromShelf(entry, false) })
      if (isDesktop) items.push({
        label: entry.directory ? '删除文件夹…' : '删除文档…', danger: true,
        run: () => {
          trashTarget.value = entry
          trashDialog.value?.showModal()
        },
      })
    } else {
      const target = event.target
      const field = target instanceof HTMLTextAreaElement || target instanceof HTMLInputElement ? target : null
      if (field === editor.value) {
        items.push({ label: '撤销', run: () => moveHistory(false) }, { label: '重做', run: () => moveHistory(true) })
      }
      if (field && !field.readOnly) {
        items.push({ label: '剪切', run: () => document.execCommand('cut') },
          { label: '粘贴', run: () => isDesktop ? perform(async () => { await request('paste') }) : document.execCommand('paste') })
      }
      items.push({ label: '复制', run: () => document.execCommand('copy') },
        { label: '全选', run: () => {
          if (field) field.select()
          else window.getSelection()?.selectAllChildren(article.value ?? document.body)
        } })
    }
    contextMenu.value = {
      x: Math.max(4, Math.min(event.clientX, window.innerWidth - 186)),
      y: Math.max(4, Math.min(event.clientY, window.innerHeight - items.length * 36 - 18)), items,
    }
  }

  async function removeFromShelf(entry: ShelfEntry, trash: boolean) {
    const affected = (path: string) => path === entry.path || (entry.directory && path.startsWith(entry.path + '/'))
    const keep = (path: string) => !affected(path)
    // 从藏笺移除目录只更新目录树，实际移入废纸篓后才清理关联标签和阅读记录。
    if (trash) {
      directories.value = directories.value.filter(keep)
      recent.value = recent.value.filter(keep)
      preferences.bookmarks = preferences.bookmarks.filter(keep)
      for (const path of unavailable.keys()) if (affected(path)) unavailable.delete(path)
      for (const tab of [...tabs.value].reverse()) {
        if (affected(tab.path)) await removeTab(tab.path)
      }
    } else {
      directories.value = directories.value.filter(path => path !== entry.path)
    }
    for (const path of expanded) if (affected(path)) expanded.delete(path)
    for (const path of Object.keys(children)) {
      if (affected(path)) delete children[path]
      else if (trash) children[path] = children[path].filter(item => keep(item.path))
    }
    rootEntries.value = rootEntries.value.filter(item => trash ? keep(item.path) : item.path !== entry.path)
    saveSettings()
    await filterShelf()
  }

  async function confirmTrash() {
    const entry = trashTarget.value
    if (!entry || deleting.value) return
    deleting.value = true
    await perform(async () => {
      const changed = tabs.value.find(tab => (tab.path === entry.path || tab.path.startsWith(entry.path + '/'))
        && (draftChanged(tab.path) || savingPath.value === tab.path))
      if (changed) throw new Error('请先保存或放弃「' + changed.name + '」的修改，再删除。')
      await request('trash', entry)
      await removeFromShelf(entry, true)
    })
    deleting.value = false
    trashDialog.value?.close()
  }

  async function selectEntry(entry: ShelfEntry) {
    if (!entry.directory) {
      await openPath(entry.path)
      return
    }
    if (expanded.has(entry.path)) {
      expanded.delete(entry.path)
      return
    }
    await perform(async () => {
      children[entry.path] = await request('list', entry.path)
      expanded.add(entry.path)
    })
  }

  async function chooseFolder() {
    await perform(async () => {
      const folder = await request('chooseFolder')
      if (!folder) return
      const added = await addFolder(folder)
      sidebar.value = true
      sidebarMode.value = 'library'
      await expandFolder(folder)
      if (added) showVerse('import')
      persist()
    })
  }

  function toggleBookmark(path = activePath.value) {
    if (!path || isNewDocument(path)) return
    preferences.bookmarks = preferences.bookmarks.includes(path)
      ? preferences.bookmarks.filter(item => item !== path)
      : [path, ...preferences.bookmarks]
    if (preferences.bookmarks.includes(path)) showVerse('bookmark')
    else clearVerse()
    persist()
  }


  return {
    sidebarMode, contextMenu, trashDialog, trashTarget, deleting, openMenu, confirmTrash,
    selectEntry, chooseFolder, toggleBookmark, isBookmarked,
  }
}
