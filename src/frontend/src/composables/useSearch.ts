import { nextTick, ref, type Ref } from 'vue'

/** 在当前正文中按字面查找，跳过操作按钮和公式的辅助文本。 */
export function useSearch(article: Ref<HTMLElement | undefined>) {
  const searchInput = ref<HTMLInputElement>()
  const searchOpen = ref(false)
  const searchTerm = ref('')
  const searchMatches = ref(0)
  const matchIndex = ref(0)
  function closeSearch() {
    searchOpen.value = false
    searchTerm.value = ''
    buildSearch()
  }

  async function showSearch() {
    searchOpen.value = true
    await nextTick()
    searchInput.value?.focus()
    searchInput.value?.select()
  }

  function buildSearch() {
    const container = article.value
    if (!container) return
    for (const mark of container.querySelectorAll('mark[data-search]')) {
      const parent = mark.parentNode
      mark.replaceWith(document.createTextNode(mark.textContent ?? ''))
      parent?.normalize()
    }
    const query = searchOpen.value ? searchTerm.value.trim() : ''
    searchMatches.value = 0
    matchIndex.value = 0
    if (!query) return
    const expression = new RegExp(query.replace(/[.*+?^\x24{}()|[\]\\]/g, '\\$&'), 'giu')
    const walker = document.createTreeWalker(container, NodeFilter.SHOW_TEXT, {
      acceptNode(node) {
        return node.parentElement?.closest('button, .katex-mathml') ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_ACCEPT
      },
    })
    // 先收集文本节点再插入高亮标记，避免遍历时再次匹配刚生成的节点。
    const nodes: Text[] = []
    for (let node = walker.nextNode(); node; node = walker.nextNode())
      nodes.push(node as Text)
    for (const node of nodes) {
      const matches = [...node.data.matchAll(expression)]
      if (!matches.length) continue
      const fragment = document.createDocumentFragment()
      let end = 0
      for (const match of matches) {
        fragment.append(node.data.slice(end, match.index))
        const mark = document.createElement('mark')
        mark.dataset.search = ''
        mark.textContent = match[0]
        fragment.append(mark)
        end = match.index! + match[0].length
        searchMatches.value++
      }
      fragment.append(node.data.slice(end))
      node.replaceWith(fragment)
    }
    if (searchMatches.value) moveMatch(0)
  }

  function moveMatch(direction: number) {
    const matches = article.value?.querySelectorAll<HTMLElement>('mark[data-search]')
    if (!matches?.length) return
    matches[matchIndex.value]?.classList.remove('current-result')
    matchIndex.value = (matchIndex.value + direction + matches.length) % matches.length
    matches[matchIndex.value].classList.add('current-result')
    matches[matchIndex.value].scrollIntoView({ block: 'nearest', inline: 'nearest' })
  }

  return {
    searchInput, searchOpen, searchTerm, searchMatches, matchIndex, showSearch, closeSearch,
    buildSearch, moveMatch,
  }
}
