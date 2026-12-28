import { computed, reactive, ref } from 'vue'
import type { ReaderDocument } from '../bridge'

/** 按文档路径维护标签顺序，使用版本号判断是否需要更新内容。 */
export function useTabs() {
  const tabs = ref<ReaderDocument[]>([])
  const activePath = ref('')
  const active = computed(() => tabs.value.find(tab => tab.path === activePath.value))
  const unavailable = reactive(new Map<string, number>())

  function setTab(document: ReaderDocument) {
    const pendingIndex = unavailable.get(document.path)
    if (pendingIndex !== undefined) {
      unavailable.delete(document.path)
      // 离线标签尚未占位，重试成功后按原会话中的相对顺序插回。
      const earlier = [...unavailable.values()].filter(index => index < pendingIndex).length
      tabs.value.splice(Math.max(0, pendingIndex - earlier), 0, document)
      return
    }
    const index = tabs.value.findIndex(tab => tab.path === document.path)
    if (index === -1)
      tabs.value.push(document)
    else if (tabs.value[index].revision !== document.revision)
      tabs.value[index] = document
  }

  return { tabs, activePath, active, unavailable, setTab }
}
