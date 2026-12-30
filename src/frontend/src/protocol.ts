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
  history?: string[]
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
  settingsBlocked?: boolean
  settings: { recent?: string[] | null; preferences?: Partial<Preferences> | null }
}

/** 宿主主动推送的事件没有请求编号，按事件名区分负载。 */
export type HostEvent =
  | { eventName: 'open'; documents: ReaderDocument[] }
  | { eventName: 'notice'; text: string }
  | { eventName: 'exitRequested' }

type Settings = { folders: string[]; recent: string[]; preferences: Preferences }
type DefaultStatus = { enabled: number; message: string }
type Call<Args extends unknown[], Result> = { args: Args; result: Result }

/** 对应 DesktopBridge.Handle。空元组禁止传参，单元素元组要求提供 value。 */
export interface DraftInfo {
  id: string
  path: string | null
  name: string
  revision: string
  savedAt: string
}

export interface SearchHit {
  line: number
  offset: number
  before: string
  match: string
  after: string
}
export interface SearchPage {
  groups: { path: string; name: string; nameMatch: boolean; hits: SearchHit[] }[]
  skipped: number
  limited: boolean
}

export interface Commands {
  searchShelf: Call<[query: { term: string; folders: string[] }], number>
  searchPage: Call<[id: number], SearchPage | null>
  cancelSearch: Call<[], null>
  listDrafts: Call<[], { items: DraftInfo[]; skipped: number }>
  cacheDraft: Call<[draft: Omit<DraftInfo, 'savedAt'> & { text: string }], null>
  readDraft: Call<[id: string], { info: DraftInfo; text: string }>
  deleteDraft: Call<[id: string], null>
  initialize: Call<[], Startup>
  ready: Call<[], null>
  chooseFiles: Call<[], ReaderDocument[]>
  chooseFolder: Call<[], string | null>
  paste: Call<[], boolean>
  trash: Call<[entry: ShelfEntry], null>
  list: Call<[directory: string], ShelfEntry[]>
  read: Call<[path: string], ReaderDocument | null>
  readLink: Call<[id: string], ReaderDocument | null>
  watch: Call<[path: string | null], null>
  refresh: Call<[query: { path: string; revision: string | null }], ReaderDocument | null>
  save: Call<[settings: Settings], null>
  previewDraft: Call<[draft: { path: string | null; source: string }], string>
  saveDocument: Call<[draft: { path: string; revision: string; source: string }], ReaderDocument>
  chooseSaveDocument: Call<[draft: { source: string; openPaths: string[] }], ReaderDocument | null>
  draftsChanged: Call<[dirty: boolean], null>
  confirmExit: Call<[], null>
  externalLink: Call<[address: string], null>
  markdownDefault: Call<[], DefaultStatus>
  chooseMarkdownDefault: Call<[enabled: boolean], DefaultStatus>
}

export type Command = keyof Commands
export type Result<K extends Command> = Commands[K]['result']

const record = (v: unknown): v is Record<string, unknown> =>
  typeof v === 'object' && v !== null && !Array.isArray(v)
const text = (v: unknown): v is string => typeof v === 'string'
const strings = (v: unknown) => Array.isArray(v) && v.every(text)
const isDocument = (v: unknown): v is ReaderDocument => record(v) && typeof v.canEdit === 'boolean'
  && [v.path, v.name, v.html, v.source, v.revision, v.encoding].every(text)
const documents = (v: unknown): v is ReaderDocument[] => Array.isArray(v) && v.every(isDocument)
const optionalDocument = (v: unknown) => v === null || isDocument(v)
const status = (v: unknown) => record(v) && typeof v.enabled === 'number' && text(v.message)
const empty = (v: unknown) => v === null

const positions = (v: unknown) => record(v) && Object.values(v).every(Number.isFinite)

// 旧版本可能缺少新增偏好字段；已存在的列表和位置记录必须可供会话恢复使用。
function preferences(v: unknown) {
  if (v == null) return true
  if (!record(v)) return false
  const session = v.session
  return [v.history, v.bookmarks].every(list => list == null || strings(list))
    && (v.positions == null || positions(v.positions))
    && [v.poetry, v.outline, v.glossarySeen].every(flag => flag === undefined || typeof flag === 'boolean')
    && (v.fontSize === undefined || (typeof v.fontSize === 'number' && v.fontSize >= 14 && v.fontSize <= 26))
    && (v.width === undefined || (typeof v.width === 'number' && v.width >= 520 && v.width <= 1100))
    && (v.theme === undefined || v.theme === 'night' || v.theme === 'paper')
    && (session == null || (record(session)
      && (session.paths == null || strings(session.paths))
      && (session.active == null || text(session.active))
      && (session.sourcePaths == null || strings(session.sourcePaths))
      && (session.sourcePositions == null || positions(session.sourcePositions))))
}

// 只检查协议要求的字段，允许新版宿主附带额外数据。
function startup(v: unknown) {
  return record(v) && [v.sampleFolder, v.samplePath, v.notesPath].every(text)
    && strings(v.directories) && strings(v.launchErrors) && documents(v.startDocuments)
    && (v.settingsBlocked === undefined || typeof v.settingsBlocked === 'boolean')
    && record(v.settings) && (v.settings.recent == null || strings(v.settings.recent))
    && preferences(v.settings.preferences)
}

const draftInfo = (v: unknown) => record(v) && [v.id, v.name, v.revision, v.savedAt].every(text)
  && (v.path === null || text(v.path))

const checks: Record<Command, (value: unknown) => boolean> = {
  searchShelf: Number.isInteger, cancelSearch: empty,
  searchPage: v => v === null || (record(v) && Number.isInteger(v.skipped) && typeof v.limited === 'boolean'
    && Array.isArray(v.groups) && v.groups.every(g => record(g) && text(g.path) && text(g.name)
      && typeof g.nameMatch === 'boolean' && Array.isArray(g.hits) && g.hits.every(h => record(h)
        && Number.isInteger(h.line) && Number.isInteger(h.offset) && [h.before, h.match, h.after].every(text)))),
  listDrafts: v => record(v) && Array.isArray(v.items) && v.items.every(draftInfo) && Number.isInteger(v.skipped),
  cacheDraft: empty, deleteDraft: empty,
  readDraft: v => record(v) && draftInfo(v.info) && text(v.text),
  initialize: startup, ready: empty, chooseFiles: documents,
  chooseFolder: v => v === null || text(v), paste: v => typeof v === 'boolean', trash: empty,
  list: v => Array.isArray(v) && v.every(item => record(item) && text(item.path)
    && text(item.name) && typeof item.directory === 'boolean'),
  read: optionalDocument, readLink: optionalDocument, watch: empty, refresh: optionalDocument,
  save: empty, previewDraft: text, saveDocument: isDocument, chooseSaveDocument: optionalDocument,
  draftsChanged: empty, confirmExit: empty, externalLink: empty,
  markdownDefault: status, chooseMarkdownDefault: status,
}

export function validResult<K extends Command>(command: K, value: unknown): value is Result<K> {
  return checks[command](value)
}

export function isHostEvent(value: unknown): value is HostEvent {
  return record(value) && (value.eventName === 'exitRequested'
    || (value.eventName === 'notice' && text(value.text))
    || (value.eventName === 'open' && documents(value.documents)))
}
