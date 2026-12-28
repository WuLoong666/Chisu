import { onBeforeUnmount, ref, watch, type Ref } from 'vue'
import type { Preferences } from '../bridge'

/** 统一处理笺语的显示时机和计时器，静阅或出现错误提示时让出显示区域。 */
export function useJianyu(
  preferences: Preferences,
  loaded: Ref<boolean>,
  quiet: Ref<boolean>,
  alert: Ref<string>,
  updateError: Ref<string>,
) {
  const launching = ref(false)
  const verseNotice = ref<'open' | 'bookmark' | 'import'>()
  let verseTimer = 0
  let launchTimer = 0

  function clearVerse() {
    clearTimeout(verseTimer)
    verseNotice.value = undefined
  }

  function showVerse(scene: NonNullable<typeof verseNotice.value>) {
    clearVerse()
    if (!loaded.value || !preferences.poetry || quiet.value) return
    launching.value = false
    verseNotice.value = scene
    verseTimer = window.setTimeout(clearVerse, scene === 'bookmark' ? 2000 : 2500)
  }

  watch([quiet, () => preferences.poetry, alert, updateError], () => {
    clearVerse()
    launching.value = false
  })

  function showLaunch() {
    launching.value = true
    launchTimer = window.setTimeout(() => { launching.value = false }, 1200)
  }

  onBeforeUnmount(() => {
    clearVerse()
    clearTimeout(launchTimer)
  })

  return { launching, verseNotice, showLaunch, clearVerse, showVerse }
}
