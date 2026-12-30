import { onBeforeUnmount, onMounted, type Ref } from 'vue'
import { isDesktop } from '../bridge'

interface ShortcutActions {
  blocked(): boolean
  dismissLaunch(): void
  dismissMenu(): boolean
  escape(): void
  editing: Ref<boolean>
  canSave(): boolean
  canSearch(): boolean
  moveHistory(redo: boolean): void
  newDocument(): void
  saveSource(): void
  showSearch(): void
  showShelfSearch(): void
  chooseFolder(): void
  chooseFiles(): void
}

/** 窗口级快捷键按弹窗、菜单和编辑状态分派，避免打断输入法组词。 */
export function useShortcuts({
  blocked, dismissLaunch, dismissMenu, escape, editing, canSave, canSearch,
  moveHistory, newDocument, saveSource, showSearch, showShelfSearch, chooseFolder, chooseFiles,
}: ShortcutActions) {
  function shortcuts(event: KeyboardEvent) {
    dismissLaunch()
    if (blocked()) return
    if (dismissMenu() && event.key === 'Escape') return
    if (event.key === 'Escape') return escape()
    if (!(event.metaKey || event.ctrlKey)) return
    const key = event.key.toLowerCase()
    if (editing.value && !event.altKey && !event.isComposing && (key === 'z' || key === 'y')) {
      if (event.target instanceof HTMLInputElement) return
      event.preventDefault()
      moveHistory(key === 'y' || event.shiftKey)
      return
    }
    if (key === 'n' && isDesktop) {
      event.preventDefault()
      if (!event.repeat) void newDocument()
    } else if (key === 's' && canSave()) {
      event.preventDefault()
      void saveSource()
    } else if (key === 'f' && event.shiftKey && isDesktop) {
      event.preventDefault()
      showShelfSearch()
    } else if (key === 'f' && canSearch()) {
      event.preventDefault()
      void showSearch()
    } else if (key === 'o' && isDesktop) {
      event.preventDefault()
      void (event.shiftKey ? chooseFolder() : chooseFiles())
    }
  }

  onMounted(() => window.addEventListener('keydown', shortcuts))
  onBeforeUnmount(() => window.removeEventListener('keydown', shortcuts))
}
