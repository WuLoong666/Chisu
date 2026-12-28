import { previewRequest } from './previewBridge'
import { isHostEvent, validResult, type Command, type Commands, type HostEvent, type Result } from './protocol'
export type { Preferences, ReaderDocument, ShelfEntry, Startup } from './protocol'

const native = window.external as unknown as {
  sendMessage?: (message: string) => void
  receiveMessage?: (handler: (message: string) => void) => void
}
export const isDesktop = !!native?.sendMessage && !!native.receiveMessage
let nextId = 0
const pending = new Map<number, (reply: Record<string, unknown>) => void>()
const subscribers = new Set<(message: HostEvent) => void>()

// 系统事件与请求回复共用一个通道。按编号匹配回复，忽略迟到和重复的消息。
native?.receiveMessage?.((data) => {
  let message: unknown
  try { message = JSON.parse(data) }
  catch { return }
  if (!message || typeof message !== 'object' || Array.isArray(message)) return
  if ('eventName' in message) {
    if (isHostEvent(message)) subscribers.forEach(callback => callback(message))
    return
  }
  if (!('id' in message) || typeof message.id !== 'number') return
  const callback = pending.get(message.id)
  pending.delete(message.id)
  callback?.(message)
})

export function subscribe(callback: (message: HostEvent) => void) {
  subscribers.add(callback)
  return () => subscribers.delete(callback)
}

/** 返回类型由命令决定。桌面端收到的 JSON 必须通过对应命令的检查。 */
export async function request<K extends Command>(command: K, ...args: Commands[K]['args']): Promise<Result<K>> {
  const [value] = args
  if (!isDesktop) {
    const result = await previewRequest(command, value)
    if (!validResult(command, result)) throw new Error('预览数据格式不正确。')
    return result
  }

  return new Promise((resolve, reject) => {
    const id = ++nextId
    // 文件选择和保存需要等待用户操作，使用较长的超时。
    const timer = window.setTimeout(() => {
      pending.delete(id)
      reject(new Error('桌面应用响应超时。'))
    }, command.startsWith('choose') || command === 'saveDocument' ? 600_000 : 15_000)
    pending.set(id, message => {
      clearTimeout(timer)
      if (typeof message.error === 'string') reject(new Error(message.error))
      else if (validResult(command, message.result)) resolve(message.result)
      else reject(new Error('桌面应用返回的数据格式不正确。'))
    })
    try { native.sendMessage!(JSON.stringify({ id, command, value })) }
    catch (error) {
      clearTimeout(timer)
      pending.delete(id)
      reject(error)
    }
  })
}
