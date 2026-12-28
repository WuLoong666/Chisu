import { beforeEach, expect, it, vi } from 'vitest'
import { ref } from 'vue'
import { request, type ShelfEntry } from '../src/bridge'
import { useLibrary } from '../src/composables/useLibrary'
import { useTabs } from '../src/composables/useTabs'
import { useReader } from '../src/composables/useReader'
import { useMarkdownDefault } from '../src/composables/useMarkdownDefault'

vi.mock('../src/bridge', () => ({ isDesktop: true, request: vi.fn() }))
beforeEach(() => vi.resetAllMocks())

it('藏笺的旧查询较晚返回时不会覆盖新查询', async () => {
  const shelf = useLibrary()
  shelf.rootEntries.value = [{ path: '/目录', name: '目录', directory: true }]
  let finish!: (entries: ShelfEntry[]) => void
  vi.mocked(request).mockReturnValueOnce(new Promise<ShelfEntry[]>(resolve => { finish = resolve }))
    .mockResolvedValueOnce([{ path: '/目录/乙.md', name: '乙.md', directory: false }])
  shelf.filter.value = '甲'
  const previous = shelf.filterShelf()
  shelf.filter.value = '乙'
  await shelf.filterShelf()
  finish([{ path: '/目录/甲.md', name: '甲.md', directory: false }])
  await previous
  expect(shelf.filteredFiles.value.map(entry => entry.name)).toEqual(['乙.md'])
  expect(shelf.filtering.value).toBe(false)
})

it('离线文件逆序恢复后仍保持标签原顺序', () => {
  const { tabs, setTab, unavailable } = useTabs()
  const open = (path: string) => setTab({
    path, name: path, html: '', source: '', revision: '1', encoding: 'utf-8', canEdit: true,
  })
  unavailable.set('甲.md', 0)
  unavailable.set('丙.md', 2)
  for (const path of ['乙.md', '丁.md', '丙.md', '甲.md', '乙.md']) open(path)
  expect(tabs.value.map(tab => tab.path)).toEqual(['甲.md', '乙.md', '丙.md', '丁.md'])
  expect(unavailable.size).toBe(0)
})

it('重复排版不重复包装表格、代码和公式，篇目保留标题层级', () => {
  const article = document.createElement('article')
  article.innerHTML = '<h2 id="part">章节</h2><table></table><pre><code>1</code></pre><span class="math">x</span>'
  const reader = useReader(ref(article), ref(), ref(), ref())
  reader.formatDocument()
  reader.formatDocument()
  expect(reader.headings.value).toEqual([{ id: 'part', title: '章节', level: 2 }])
  for (const selector of ['.table-scroll', '.code-block button', '.katex'])
    expect(article.querySelectorAll(selector)).toHaveLength(1)
})

it('等待 macOS 回应期间不重复请求更改默认应用', async () => {
  const setting = useMarkdownDefault(ref(''))
  vi.mocked(request).mockResolvedValueOnce({ enabled: 1, message: '' })
  await Promise.all([setting.markdownDefault(true), setting.markdownDefault(true)])
  expect(request).toHaveBeenCalledTimes(1)
  expect(request).toHaveBeenCalledWith('chooseMarkdownDefault', true)
  expect(setting.defaultHandler.value).toBe(1)
  expect(setting.defaultPending.value).toBe(false)
})
