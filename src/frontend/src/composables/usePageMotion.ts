import { nextTick, watch, type Ref } from 'vue'
import type { ReaderDocument } from '../bridge'

/** 根据标签顺序决定转场方向，切换原文模式时使用较短的纵向动画。 */
export function usePageMotion(
  tabs: Ref<ReaderDocument[]>,
  activePath: Ref<string>,
  showSource: Ref<boolean>,
  reader: Ref<HTMLElement | undefined>,
) {
  const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)')
  let pageMotion: Animation | undefined

  watch([activePath, showSource], async ([path, source], [previous, wasSource]) => {
    // 连续切换时取消上一段动画，等待新标签完成渲染后再定位。
    pageMotion?.cancel()
    await nextTick()
    if (path !== activePath.value || source !== showSource.value || !reader.value) return
    const tab = document.querySelector<HTMLElement>('.tabs .tab.active:not([inert])')
    tab?.scrollIntoView({ block: 'nearest', inline: 'nearest', behavior: reducedMotion.matches ? 'instant' : 'smooth' })
    if (reducedMotion.matches) return

    const before = tabs.value.findIndex(item => item.path === previous)
    const after = tabs.value.findIndex(item => item.path === path)
    const modeChange = previous === path && source !== wasSource
    const horizontal = !modeChange && before >= 0 && after >= 0
    const start = horizontal ? 'translateX(' + (after > before ? 9 : -9) + 'px)' : 'translateY(5px)'
    pageMotion = reader.value.animate([
      { opacity: modeChange ? 0.65 : 0.42, transform: start },
      { opacity: 1, transform: 'none' },
    ], { duration: modeChange ? 160 : 210, easing: 'cubic-bezier(.22, .75, .25, 1)' })
  }, { flush: 'post' })

  return { reducedMotion }
}
