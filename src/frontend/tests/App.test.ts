import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import App from '../src/App.vue'
import { request, subscribe } from '../src/bridge'

vi.mock('../src/bridge', () => ({
  isDesktop: true, request: vi.fn(), subscribe: vi.fn(() => () => {}),
}))

const documents = ['梅花', '尺素'].map(name => ({
  path: '/' + name + '.md', name: name + '.md', encoding: 'utf-8', canEdit: true,
  html: '<h1 data-line="0" id="title">' + name + '</h1><p>甲.乙 甲.乙</p>', source: name, revision: '1',
}))
let view: VueWrapper
const animate = vi.fn(() => ({ cancel: vi.fn() }))
let reduced = false

beforeEach(() => {
  reduced = false
  animate.mockClear()
  vi.stubGlobal('matchMedia', () => ({ matches: reduced }))
  Object.assign(HTMLElement.prototype, { scrollIntoView() {}, scrollTo() {}, animate })
  Object.assign(HTMLDialogElement.prototype, {
    showModal(this: HTMLDialogElement) { this.open = true },
    close(this: HTMLDialogElement) { this.open = false },
  })
})

afterEach(() => {
  view?.unmount()
  vi.unstubAllGlobals()
  vi.resetAllMocks()
})

async function launch(restore = false, items: import('../src/protocol').DraftInfo[] = []) {
  vi.mocked(request).mockImplementation(async (command, value?: unknown) => {
    switch (command) {
      case 'initialize': return {
        sampleFolder: '/samples', samplePath: documents[0].path, notesPath: documents[1].path,
        directories: [], startDocuments: [], launchErrors: [],
        settings: { preferences: { session: restore ? {
          paths: documents.map(d => d.path), active: documents[1].path,
          sourcePaths: [documents[1].path], sourcePositions: {},
        } : undefined } },
      }
      case 'searchShelf': return 1
      case 'searchPage': return {
        groups: [{ path: '/尺素.md', name: '尺素.md', nameMatch: true,
          hits: [{ line: 0, offset: 0, before: '', match: '尺素', after: '' }] }],
        skipped: 0, limited: false,
      }
      case 'listDrafts': return { items, skipped: 0 }
      case 'readDraft': return { info: items.find(item => item.id === value)!, text: '找回的原文' }
      case 'list': return documents.map(({ path, name }) => ({ path, name, directory: false }))
      case 'read': return documents.find(doc => doc.path === value) ?? null
      case 'markdownDefault': return { enabled: 0, message: '' }
      case 'previewDraft': return '<p>' + (value as {source: string}).source + '</p>'
      case 'chooseSaveDocument': return null
      default: return null
    }
  })
  view = mount(App, { attachTo: document.body })
  await flushPromises()
  expect(request).toHaveBeenCalledWith('ready')
}

async function click(label: string) {
  await view.get('button[aria-label="' + label + '"]').trigger('click')
  await flushPromises()
}

async function key(key: string) {
  window.dispatchEvent(new KeyboardEvent('keydown', { key, metaKey: true }))
  await flushPromises()
}

it('恢复上次的标签顺序、活动文档和原文模式', async () => {
  await launch(true)
  expect(view.findAll('.tab-label').map(t => t.text())).toEqual(['梅花.md', '尺素.md'])
  expect(view.get('.tab.active').text()).toBe('尺素.md')
  expect(view.get('textarea').element.value).toBe('尺素')
})

it('原文撤销和重做后直接预览，保留草稿且不写盘', async () => {
  await launch()
  await click('编辑 Markdown 原文')
  await view.get('textarea').setValue('改稿')
  await key('z')
  expect(view.get('textarea').element.value).toBe('梅花')
  await key('y')
  expect(view.get('textarea').element.value).toBe('改稿')
  await click('返回排版视图')
  expect(view.get('article').text()).toBe('改稿')
  expect(view.find('.draft-dot').exists()).toBe(true)
  expect(vi.mocked(request).mock.calls.some(([cmd]) => cmd === 'saveDocument')).toBe(false)
})

it('取消首次保存后仍保留新文档，关闭时再次确认', async () => {
  await launch()
  await key('n')
  await view.get('textarea').setValue('未保存')
  await key('s')
  expect(request).toHaveBeenCalledWith('chooseSaveDocument', {
    source: '未保存', openPaths: documents.map(doc => doc.path),
  })
  await click('关闭 未命名.md')
  const dialog = view.get('dialog[open]')
  expect(dialog.text()).toContain('未命名.md')
  await dialog.get('button').trigger('click')
  expect(view.get('textarea').element.value).toBe('未保存')
})

it('查找按字面匹配并支持循环和清除', async () => {
  await launch()
  await key('f')
  await view.get('input[aria-label="在当前文档查找"]').setValue('.')
  expect(view.findAll('mark[data-search]')).toHaveLength(2)
  await click('下一个匹配')
  expect(view.findAll('mark')[1].classes()).toContain('current-result')
  await click('下一个匹配')
  expect(view.findAll('mark')[0].classes()).toContain('current-result')
  await click('关闭搜索')
  expect(view.find('mark').exists()).toBe(false)
  expect(view.get('article p').text()).toBe('甲.乙 甲.乙')
})

it('收藏显示笺语，切换侧栏和语法面板保留布局状态', async () => {
  await launch()
  await click('收藏当前文档')
  expect(view.get('.verse-notice').text()).toContain('已收入珍笺')
  await click('收起藏笺')
  await click('查看 Markdown 语法说明')
  expect(view.get('.app').classes()).toEqual(expect.arrayContaining(['no-sidebar', 'with-syntax']))
  await click('关闭语法说明')
  expect(view.get('.app').classes()).not.toContain('with-syntax')
  expect(view.get('.bookmark-button').attributes('aria-pressed')).toBe('true')
})

it('切换标签和切换原文分别使用横移与淡入动画', async () => {
  await launch()
  await view.findAll('.tab-label')[1].trigger('click')
  await flushPromises()
  expect(animate).toHaveBeenLastCalledWith([
    { opacity: 0.42, transform: 'translateX(9px)' }, { opacity: 1, transform: 'none' },
  ], expect.objectContaining({ duration: 210 }))
  await click('编辑 Markdown 原文')
  expect(animate).toHaveBeenLastCalledWith(expect.any(Array), expect.objectContaining({ duration: 160 }))
})

it('系统要求减少动态效果时不播放页面动画', async () => {
  reduced = true
  await launch()
  await click('编辑 Markdown 原文')
  expect(animate).not.toHaveBeenCalled()
})

it('保存冲突保留当前草稿和原版本号', async () => {
  await launch()
  await click('编辑 Markdown 原文')
  await view.get('textarea').setValue('本地内容')
  vi.mocked(request).mockRejectedValueOnce(new Error('磁盘已更改'))
  await key('s')
  expect(request).toHaveBeenCalledWith('saveDocument', {
    path: documents[0].path, revision: '1', source: '本地内容',
  })
  expect(view.get('.notice').text()).toContain('磁盘已更改')
  expect(view.get('textarea').element.value).toBe('本地内容')
  expect(view.find('.draft-dot').exists()).toBe(true)
})

it('多个标签独立保留编辑历史，新输入会清空重做栈', async () => {
  await launch()
  await click('编辑 Markdown 原文')
  await view.get('textarea').setValue('第一稿')
  await view.findAll('.tab-label')[1].trigger('click')
  await click('编辑 Markdown 原文')
  await view.get('textarea').setValue('第二稿')
  await key('z')
  await view.get('textarea').setValue('新稿')
  await key('y')
  expect(view.get('textarea').element.value).toBe('新稿')
  await view.findAll('.tab-label')[0].trigger('click')
  await flushPromises()
  expect(view.get('textarea').element.value).toBe('第一稿')
  await key('z')
  expect(view.get('textarea').element.value).toBe('梅花')
})

async function requestExit() {
  vi.mocked(subscribe).mock.calls[0][0]({ eventName: 'exitRequested' })
  await flushPromises()
}

it('退出时取消首次保存不会确认退出，放弃后才退出', async () => {
  await launch()
  await key('n')
  await view.get('textarea').setValue('草稿')
  await requestExit()
  await view.get('dialog[open] .save-source').trigger('click')
  await flushPromises()
  expect(request).not.toHaveBeenCalledWith('confirmExit')
  expect(view.get('textarea').element.value).toBe('草稿')
  await requestExit()
  await view.get('dialog[open]').findAll('button')[1].trigger('click')
  await flushPromises()
  expect(request).toHaveBeenCalledWith('confirmExit')
})

it('设置保存失败时等待用户重试', async () => {
  await launch()
  vi.mocked(request).mockRejectedValueOnce(new Error('写入失败'))
  await requestExit()
  expect(view.get('dialog[open]').text()).toContain('设置未能保存')
  expect(request).not.toHaveBeenCalledWith('confirmExit')
  await view.get('dialog[open]').findAll('button')[2].trigger('click')
  await flushPromises()
  expect(request).toHaveBeenCalledWith('confirmExit')
})

it('关闭非活动标签立即更新会话，临时草稿不写入路径列表', async () => {
  await launch()
  await key('n')
  await click('关闭 梅花.md')
  const save = vi.mocked(request).mock.calls.filter(([cmd]) => cmd === 'save').at(-1)
  expect(save?.[1]).toMatchObject({ preferences: { session: { paths: ['/尺素.md'], active: '/尺素.md' } } })
})

it('右键和退出弹窗打开时保持快捷键优先级', async () => {
  await launch()
  await view.get('.app').trigger('contextmenu')
  await key('Escape')
  expect(view.find('.context-menu').exists()).toBe(false)
  await key('n')
  await requestExit()
  await key('n')
  expect(view.findAll('.tab')).toHaveLength(3)
  expect(view.get('dialog[open]').text()).toContain('未命名.md')
})

it('藏笺收藏同步到珍笺，打开后保留旧标签', async () => {
  await launch()
  await click('收藏到珍笺：尺素.md')
  await view.findAll('.side-nav button')[1].trigger('click')
  expect(view.get('.history-row').text()).toBe('尺素.md')
  await view.get('.history-row').trigger('click')
  await flushPromises()
  expect(view.get('.tab.active').text()).toBe('尺素.md')
  expect(view.findAll('.tab')).toHaveLength(2)
})

it('藏笺右键删除前检查草稿，存在修改时阻止移入废纸篓', async () => {
  await launch()
  await click('编辑 Markdown 原文')
  await view.get('textarea').setValue('待保存')
  await view.get('.tree-item').trigger('contextmenu')
  await view.get('.context-menu .danger').trigger('click')
  expect(view.get('dialog[open]').text()).toContain('梅花.md')
  await view.get('dialog[open] .save-source').trigger('click')
  await flushPromises()
  expect(view.get('.notice').text()).toContain('请先保存或放弃')
  expect(vi.mocked(request).mock.calls.some(([cmd]) => cmd === 'trash')).toBe(false)
  expect(view.get('textarea').element.value).toBe('待保存')
})

it('首次保存成功后替换临时路径，关闭时无需重复确认', async () => {
  await launch()
  await click('新建空白文档 ⌘N')
  await view.get('textarea').setValue('信笺')
  vi.mocked(request).mockResolvedValueOnce({ ...documents[0], path: '/信.md', name: '信.md', source: '信笺' })
  await key('s')
  expect(view.get('.tab.active .tab-label').attributes('title')).toBe('/信.md')
  expect(view.find('.draft-dot').exists()).toBe(false)
  await click('关闭 信.md')
  expect(view.find('dialog[open]').exists()).toBe(false)
  expect(view.findAll('.tab')).toHaveLength(2)
})

it('A1 首次保存返回已打开的路径时保留两份草稿', async () => {
  await launch()
  await click('编辑 Markdown 原文')
  await view.get('textarea').setValue('第一篇不可丢弃')
  await key('n')
  await view.get('textarea').setValue('第二篇')
  vi.mocked(request).mockResolvedValueOnce({ ...documents[0], source: '第二篇', revision: '2' })
  await key('s')
  expect(view.findAll('.draft-dot')).toHaveLength(2)
  expect(view.get('textarea').element.value).toBe('第二篇')
  await view.findAll('.tab-label')[0].trigger('click')
  await flushPromises()
  expect(view.get('textarea').element.value).toBe('第一篇不可丢弃')
})

const snapshot = { id: 'abc', path: '/梅花.md', revision: '1', name: '梅花.md', savedAt: new Date().toISOString() }

it('续笺可稍后恢复，放弃修改后清理缓存', async () => {
  await launch(false, [snapshot])
  await view.get('.recovery[open] .close-actions button:nth-child(2)').trigger('click')
  await view.get('.recovery-entry').trigger('click')
  await view.get('.recovery .save-source').trigger('click')
  await flushPromises()
  expect(view.get('textarea').element.value).toBe('找回的原文')
  expect(view.findAll('.tab')).toHaveLength(2)
  await key('z')
  await click('关闭 梅花.md')
  await view.get('dialog[open] .close-actions button:nth-child(2)').trigger('click')
  await flushPromises()
  expect(request).toHaveBeenCalledWith('deleteDraft', snapshot.id)
})

it('外部版本变化时保留原标签并打开独立副本', async () => {
  await launch(false, [{ ...snapshot, revision: '旧版本' }])
  await view.get('.recovery .save-source').trigger('click')
  await flushPromises()
  expect(view.findAll('.tab')).toHaveLength(3)
  expect(view.get('textarea').element.value).toBe('找回的原文')
  await key('s')
  expect(request).toHaveBeenCalledWith('chooseSaveDocument', expect.objectContaining({ source: '找回的原文' }))
})

it('续笺按标签独立防抖并清除撤销后的缓存', async () => {
  await launch()
  vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout'] })
  try {
    await click('编辑 Markdown 原文')
    await view.get('textarea').setValue('甲')
    await vi.advanceTimersByTimeAsync(1200)
    await key('n')
    await view.get('textarea').setValue('乙')
    await vi.advanceTimersByTimeAsync(799)
    expect(request).not.toHaveBeenCalledWith('cacheDraft', expect.anything())
    await vi.advanceTimersByTimeAsync(1201)
    expect(request).toHaveBeenCalledWith('cacheDraft', expect.objectContaining({ text: '甲', path: '/梅花.md' }))
    expect(request).toHaveBeenCalledWith('cacheDraft', expect.objectContaining({ text: '乙', path: null }))
    await view.findAll('.tab-label')[0].trigger('click')
    await key('z')
    expect(request).toHaveBeenCalledWith('deleteDraft', expect.any(String))
  } finally { vi.useRealTimers() }
})

it('未命名草稿恢复后首次保存成功才删除缓存', async () => {
  await launch(false, [{ ...snapshot, path: null, name: '未命名.md' }])
  await view.get('.recovery .save-source').trigger('click')
  await flushPromises()
  await key('s')
  expect(request).not.toHaveBeenCalledWith('deleteDraft', snapshot.id)
  vi.mocked(request).mockResolvedValueOnce({ ...documents[0], name: '信.md', path: '/信.md', source: '找回的原文' })
  await key('s')
  expect(request).toHaveBeenCalledWith('deleteDraft', snapshot.id)
})

it('放弃续笺需二次确认', async () => {
  await launch(false, [snapshot])
  const button = view.get('.recovery .close-actions button')
  await button.trigger('click')
  expect(request).not.toHaveBeenCalledWith('deleteDraft', snapshot.id)
  await button.trigger('click')
  await flushPromises()
  expect(request).toHaveBeenCalledWith('deleteDraft', snapshot.id)
  expect(view.find('.recovery-entry').exists()).toBe(false)
})

it('寻笺快捷键展开侧栏，点击正文结果定位到另一篇文档', async () => {
  await launch()
  await click('收起藏笺')
  window.dispatchEvent(new KeyboardEvent('keydown', { key: 'f', metaKey: true, shiftKey: true }))
  await flushPromises()
  expect(view.get('.app').classes()).not.toContain('no-sidebar')
  await view.get('.seek input').setValue('尺素')
  await vi.waitFor(() => expect(view.find('.seek-hit').exists()).toBe(true))
  expect(view.get('.seek-hit mark').text()).toBe('尺素')
  await view.get('.seek-hit').trigger('click')
  await flushPromises()
  expect(view.get('.tab.active').text()).toBe('尺素.md')
  expect(view.get('article mark.current-result').text()).toBe('尺素')
})

it('退出寻笺取消检索，不改变当前原文草稿', async () => {
  await launch()
  await click('编辑 Markdown 原文')
  await view.get('textarea').setValue('待保存')
  await view.findAll('.side-nav button')[2].trigger('click')
  await view.get('.seek input').setValue('梅')
  await click('退出寻笺')
  expect(request).toHaveBeenCalledWith('cancelSearch')
  expect(view.get('textarea').element.value).toBe('待保存')
})
