import { computed, ref, type Ref } from 'vue'
import { request, isDesktop } from '../bridge'
import { errorText } from '../errors'

/** 查询或更改 macOS 的 Markdown 默认应用，等待系统回调期间阻止重复请求。 */
export function useMarkdownDefault(alert: Ref<string>) {
  const defaultHandler = ref<number | null>(null)
  const defaultPending = ref(false)
  const defaultNotice = ref('')

  async function markdownDefault(change = false) {
    if (!isDesktop || defaultPending.value) return
    defaultPending.value = true
    defaultNotice.value = ''
    try {
      const result = change
        ? await request('chooseMarkdownDefault', defaultHandler.value !== 1)
        : await request('markdownDefault')
      defaultHandler.value = result.enabled
      defaultNotice.value = result.message
    } catch (error) {
      defaultHandler.value = null
      defaultNotice.value = errorText(error)
    } finally {
      defaultPending.value = false
      if (change && defaultNotice.value) alert.value = defaultNotice.value
    }
  }

  function refreshDefaultHandler() {
    void markdownDefault()
  }

  const defaultHint = computed(() => {
    if (defaultPending.value) return '正在等待 macOS 响应…'
    if (defaultHandler.value === null || defaultHandler.value < 0)
      return defaultNotice.value || '正在读取默认打开方式…'
    return defaultHandler.value === 1
      ? '已用尺素默认打开 Markdown，点击恢复其他应用'
      : '点击将尺素设为 Markdown 默认打开应用'
  })

  return { defaultPending, defaultHandler, defaultHint, markdownDefault, refreshDefaultHandler }
}
