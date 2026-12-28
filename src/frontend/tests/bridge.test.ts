import { afterEach, beforeEach, expect, it, vi } from 'vitest'
import { validResult } from '../src/protocol'

let receive: (data: string) => void
const send = vi.fn<(data: string) => void>()
const reply = (index: number, payload: object) => {
  const { id } = JSON.parse(send.mock.calls[index][0])
  receive(JSON.stringify({ id, ...payload }))
}

beforeEach(() => {
  vi.resetModules()
  vi.useFakeTimers()
  send.mockReset()
  vi.stubGlobal('external', {
    sendMessage: send,
    receiveMessage(callback: typeof receive) { receive = callback },
  })
})

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

it('并发请求按编号匹配，忽略重复回复', async () => {
  const { request } = await import('../src/bridge')
  const list = request('list', '/藏笺')
  const folder = request('chooseFolder')
  expect(JSON.parse(send.mock.calls[0][0])).toMatchObject({ command: 'list', value: '/藏笺' })
  expect(JSON.parse(send.mock.calls[1][0])).not.toHaveProperty('value')
  reply(1, { result: '/新目录' })
  reply(1, { result: null })
  reply(0, { result: [] })
  await expect(Promise.all([list, folder])).resolves.toEqual([[], '/新目录'])
  expect(vi.getTimerCount()).toBe(0)
})

it('非法 JSON 和残缺事件不影响后续通知，取消订阅后不再接收', async () => {
  const { subscribe } = await import('../src/bridge')
  const listener = vi.fn()
  const stop = subscribe(listener)
  receive('{')
  receive('{"eventName":"open","documents":[{}]}')
  receive('{"eventName":"notice","text":"提示"}')
  stop()
  receive('{"eventName":"exitRequested"}')
  expect(listener).toHaveBeenCalledExactlyOnceWith({ eventName: 'notice', text: '提示' })
})

it('区分无更新、错误回复和损坏的文档', async () => {
  const { request } = await import('../src/bridge')
  const refresh = request('refresh', { path: '/甲.md', revision: '1' })
  reply(0, { result: null })
  await expect(refresh).resolves.toBeNull()
  const read = request('read', '/甲.md')
  reply(1, { result: { path: '/甲.md' } })
  await expect(read).rejects.toThrow('格式')
  const save = request('saveDocument', { path: '/甲.md', revision: '1', source: '正文' })
  reply(2, { error: '外部修改' })
  await expect(save).rejects.toThrow('外部修改')
})

it('普通请求超时后仍可等待文件选择，迟到回复不影响其他请求', async () => {
  const { request } = await import('../src/bridge')
  const expired = expect(request('ready')).rejects.toThrow('超时')
  const choose = request('chooseSaveDocument', { source: '草稿', openPaths: [] })
  await vi.advanceTimersByTimeAsync(15000)
  await expired
  reply(0, { result: null })
  reply(1, { result: null })
  await expect(choose).resolves.toBeNull()
  expect(vi.getTimerCount()).toBe(0)
})

it('宿主发送失败立即清理计时器', async () => {
  const { request } = await import('../src/bridge')
  send.mockImplementationOnce(() => { throw new Error('未连接') })
  await expect(request('ready')).rejects.toThrow('未连接')
  expect(vi.getTimerCount()).toBe(0)
})

it('兼容旧配置与空配置，拒绝无法恢复的标签路径', () => {
  const valid = (preferences: unknown) => validResult('initialize', {
    sampleFolder: '/', samplePath: '/甲.md', notesPath: '/乙.md', directories: [],
    startDocuments: [], launchErrors: [], settings: { recent: null, preferences },
  })
  expect(valid(null)).toBe(true)
  expect(valid({ session: { paths: ['/甲.md'] }, extra: 1 })).toBe(true)
  expect(valid({ session: { paths: [null] } })).toBe(false)
})

it('浏览器预览通过同一协议读取样例，保存偏好不调用桌面端', async () => {
  vi.stubGlobal('external', {})
  const storage = new Map<string, string>()
  vi.stubGlobal('localStorage', { getItem: storage.get.bind(storage), setItem: storage.set.bind(storage) })
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ ok: true, json: async () => ({
    sampleFolder: '/', samplePath: '/甲.md', notesPath: '/乙.md', directories: { '/': [] },
    documents: {}, links: {},
  }) }))
  const { request } = await import('../src/bridge')
  const startup = await request('initialize')
  await expect(request('list', startup.sampleFolder)).resolves.toEqual([])
  await expect(request('read', '/不存在.md')).resolves.toBeNull()
  await request('save', {
    folders: [], recent: [], preferences: {
      theme: 'night', poetry: false, fontSize: 18, width: 900, outline: true,
      bookmarks: [], positions: {}, glossarySeen: true,
    },
  })
  expect((await request('initialize')).settings.preferences?.theme).toBe('night')
  expect(send).not.toHaveBeenCalled()
})
