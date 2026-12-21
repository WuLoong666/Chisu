export interface ReaderDocument {
  path: string
  name: string
  html: string
  source: string
  canEdit: boolean
  revision: string
  encoding: string
}

export interface ShelfEntry {
  path: string
  name: string
  directory: boolean
}

export interface Preferences {
  poetry: boolean
  theme: 'paper' | 'night'
  fontSize: number
  width: number
  outline: boolean
  glossarySeen: boolean
  bookmarks: string[]
  positions: Record<string, number>
  session?: {
    paths: string[]
    active: string
    sourcePaths: string[]
    sourcePositions: Record<string, number>
  }
}

export interface Startup {
  sampleFolder: string
  samplePath: string
  notesPath: string
  directories: string[]
  startDocuments: ReaderDocument[]
  launchErrors: string[]
  settings: { recent?: string[]; preferences?: Partial<Preferences> }
}

interface Preview {
  sampleFolder: string
  samplePath: string
  notesPath: string
  directories: Record<string, ShelfEntry[]>
  documents: Record<string, ReaderDocument>
  links: Record<string, string>
}

interface HostMessage {
  id?: number
  result?: unknown
  error?: string
  eventName?: 'open' | 'notice' | 'exitRequested'
  documents?: ReaderDocument[]
  text?: string
}

const native = window.external as unknown as {
  sendMessage?: (message: string) => void
  receiveMessage?: (handler: (message: string) => void) => void
}
export const isDesktop = !!native?.sendMessage && !!native.receiveMessage
let nextId = 0
const pending = new Map<number, (message: HostMessage) => void>()
const subscribers = new Set<(message: HostMessage) => void>()
let preview: Promise<Preview> | undefined

native?.receiveMessage?.((data) => {
  const message = JSON.parse(data) as HostMessage
  if (message.eventName) {
    subscribers.forEach(callback => callback(message))
  } else if (message.id !== undefined) {
    pending.get(message.id)?.(message)
    pending.delete(message.id)
  }
})

export function subscribe(callback: (message: HostMessage) => void) {
  subscribers.add(callback)
  return () => subscribers.delete(callback)
}

export function request<T>(command: string, value?: unknown): Promise<T> {
  if (!isDesktop)
    return previewRequest(command, value) as Promise<T>

  return new Promise<T>((resolve, reject) => {
    const id = ++nextId
    const timer = window.setTimeout(() => {
      pending.delete(id)
      reject(new Error('桌面应用响应超时。'))
    }, command.startsWith('choose') ? 600_000 : 15_000)
    pending.set(id, message => {
      clearTimeout(timer)
      if (message.error) reject(new Error(message.error))
      else resolve(message.result as T)
    })
    native.sendMessage!(JSON.stringify({ id, command, value }))
  })
}

async function previewRequest(command: string, value: unknown) {
  preview ??= fetch('./preview.json').then(response => {
    if (!response.ok) throw new Error('请通过尺素桌面应用启动阅读器。')
    return response.json() as Promise<Preview>
  })
  const data = await preview
  switch (command) {
    case 'initialize':
      return {
        sampleFolder: data.sampleFolder, samplePath: data.samplePath, notesPath: data.notesPath,
        directories: [], startDocuments: [], launchErrors: [],
        settings: JSON.parse(localStorage.getItem('chisu-preview') ?? '{}'),
      } satisfies Startup
    case 'list': return data.directories[String(value)] ?? []
    case 'read': return data.documents[String(value)] ?? null
    case 'readLink': return data.documents[data.links[String(value)]] ?? null
    case 'save': localStorage.setItem('chisu-preview', JSON.stringify(value)); return null
    case 'externalLink': window.open(String(value), '_blank', 'noopener,noreferrer'); return null
    default: return null
  }
}
