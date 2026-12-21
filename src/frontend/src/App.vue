<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, reactive, ref, watch } from 'vue'
import {
  Bookmark, BookOpen, CircleHelp, FilePenLine, Palette, Save, Undo2, ChevronDown, ChevronRight, ChevronUp, Clock3, FilePlus2, FileText, FolderOpen,
  List, Mail, Maximize, Minimize, PanelLeft, PanelRight, Plus, RotateCw, Search, Settings, X,
} from 'lucide-vue-next'
import hljs from 'highlight.js/lib/core'
import bash from 'highlight.js/lib/languages/bash'
import csharp from 'highlight.js/lib/languages/csharp'
import javascript from 'highlight.js/lib/languages/javascript'
import json from 'highlight.js/lib/languages/json'
import python from 'highlight.js/lib/languages/python'
import sql from 'highlight.js/lib/languages/sql'
import typescript from 'highlight.js/lib/languages/typescript'
import katex from 'katex'
import { jianyu } from './jianyu'
import { mapPosition } from './readingPosition'
import ShelfTree from './ShelfTree.vue'
import { isDesktop, request, subscribe } from './bridge'
import type { Preferences, ReaderDocument, ShelfEntry, Startup } from './bridge'

for (const [name, language] of Object.entries({ bash, csharp, javascript, json, python, sql, typescript }))
  hljs.registerLanguage(name, language)

const glossary = [
  ['藏笺', '本地文件夹与文档'], ['旧笺', '最近阅读'], ['珍笺', '我的收藏'], ['展笺', '完整阅读界面'],
  ['篇目', '章节目录'], ['轻阅', '快速查看单个文件'], ['静阅', '沉浸式阅读'], ['笺衣', '主题与排版设置'],
]
const preferences = reactive<Preferences>({
  poetry: true, theme: 'paper', fontSize: 18, width: 900, outline: true, glossarySeen: false, bookmarks: [], positions: {},
})
const tabs = ref<ReaderDocument[]>([])
const activePath = ref('')
const active = computed(() => tabs.value.find(tab => tab.path === activePath.value))
const sourceTabs = reactive(new Set<string>())
const sourcePositions = new Map<string, number>()
const showSource = computed(() => sourceTabs.has(activePath.value))
type EditState = { text: string; start: number; end: number }
type Draft = {
  preview?: string
  text: string
  original: string
  revision: string
  undo: EditState[]
  redo: EditState[]
}
const drafts = reactive(new Map<string, Draft>())
const activeDraft = computed(() => drafts.get(activePath.value))
const savingPath = ref('')
const discardPath = ref('')
const editor = ref<HTMLTextAreaElement>()
const closeDialog = ref<HTMLDialogElement>()
const closeRequest = ref<{ paths: string[]; exit: boolean }>()
const resolvingClose = ref(false)
const editing = computed(() => showSource.value && !!activeDraft.value)
const isNewDocument = (path: string) => path.startsWith('draft:')
const draftChanged = (path: string) => {
  const draft = drafts.get(path)
  return !!draft && (isNewDocument(path) || draft.text !== draft.original)
}
const hasUnsavedDrafts = computed(() => [...drafts.keys()].some(draftChanged))
const isBookmarked = computed(() => !!active.value && preferences.bookmarks.includes(active.value.path))
const rootEntries = ref<ShelfEntry[]>([])
const directories = ref<string[]>([])
const children = reactive<Record<string, ShelfEntry[]>>({})
const expanded = reactive(new Set<string>())
const recent = ref<string[]>([])
const headings = ref<{ id: string; title: string; level: number }[]>([])
const currentHeading = ref('')
const progress = ref(0)
const sidebar = ref(true)
const quiet = ref(false)
const syntaxOpen = ref(false)
const showSyntax = computed(() => syntaxOpen.value && !quiet.value)
const syntaxExamples = [
  ['标题', '井号后加空格，数量表示层级。', '# 一级标题\n## 二级标题'],
  ['强调', '用星号包住需要强调的文字。', '**粗体** 和 *斜体*'],
  ['删除线', '两侧各加两个波浪号。', '~~已删文字~~'],
  ['列表', '每项单独一行，用短横线或数字开头。', '- 梅花\n- 尺素\n\n1. 起草\n2. 校对'],
  ['任务', '方括号内留空格或填 x。', '- [ ] 待办\n- [x] 已完成'],
  ['引用', '在行首加大于号。', '> 驿寄梅花，鱼传尺素。'],
  ['链接', '方括号写名称，圆括号写地址。', '[阅读笔记](./笔记.md)'],
  ['图片', '在链接前加感叹号，路径相对当前文档。', '![梅花](./梅花.jpg)'],
  ['行内代码', '用一对反引号包住代码。', '`print(42)`'],
  ['代码块', '用三枚反引号围住多行代码，首行可标明语言。', '```python\nprint(42)\n```'],
  ['表格', '竖线分列，第二行分隔表头和内容。', '| 题目 | 作者 |\n| --- | --- |\n| 踏莎行 | 秦观 |'],
  ['数学公式', '行内公式用单个美元符号包围。', '$a^2 + b^2 = c^2$'],
]
const showOutline = computed(() => !showSyntax.value && preferences.outline && !quiet.value && !showSource.value)
const popover = ref<'glossary' | 'appearance' | null>(null)
const sidebarMode = ref<'library' | 'recent' | 'saved'>('library')
const reader = ref<HTMLElement>()
const article = ref<HTMLElement>()
const searchInput = ref<HTMLInputElement>()
const searchOpen = ref(false)
const searchTerm = ref('')
const searchMatches = ref(0)
const matchIndex = ref(0)
const filterOpen = ref(false)
const filter = ref('')
const filteredFiles = ref<ShelfEntry[]>([])
const filtering = ref(false)
const alert = ref('')
const updateError = ref('')
const refreshing = ref(false)
const busy = ref(false)
const loaded = ref(false)
let sampleFolder = ''
let saveTimer = 0
let refreshTimer = 0
let filterRun = 0
let activation = 0
let blankCount = 0

const fileName = (path: string) => path.split('/').at(-1) ?? path
const scrollPosition = () => editor.value?.scrollTop ?? reader.value?.scrollTop ?? 0
const errorText = (error: unknown) => error instanceof Error ? error.message : '此操作未能完成。'
const readingStyle = computed(() => ({
  '--reading-size': preferences.fontSize + 'px',
  '--reading-width': preferences.width + 'px',
}))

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

function rememberPosition() {
  const path = activePath.value
  if (!path) return
  if (showSource.value)
    sourcePositions.set(path, scrollPosition())
  else if (!isNewDocument(path))
    preferences.positions[path] = scrollPosition()
}

function restoreView() {
  formatDocument()
  const path = activePath.value
  const position = showSource.value ? sourcePositions.get(path) : preferences.positions[path]
  const viewport = editor.value ?? reader.value
  viewport?.scrollTo({ top: position ?? 0, left: 0 })
  updateScroll()
  buildSearch()
}

watch(hasUnsavedDrafts, dirty => {
  if (isDesktop) void request('draftsChanged', dirty).catch(error => { alert.value = errorText(error) })
}, { flush: 'sync' })

function persist() {
  if (!loaded.value) return
  clearTimeout(saveTimer)
  saveTimer = window.setTimeout(saveSettings, 225)
}

function sessionPaths() {
  return tabs.value.map(tab => tab.path).filter(path => !isNewDocument(path))
}

// Save tab changes immediately, including closing an inactive tab or the last tab.
watch([sessionPaths, activePath, showSource], () => {
  if (loaded.value) saveSettings()
}, { flush: 'post' })

function saveSettings() {
  if (!loaded.value) return
  clearTimeout(saveTimer)
  const paths = sessionPaths()
  const session = {
    paths,
    active: paths.includes(activePath.value) ? activePath.value : paths[0] ?? '',
    sourcePaths: paths.filter(path => sourceTabs.has(path)),
    sourcePositions: Object.fromEntries(paths.map(path => [path, sourcePositions.get(path) ?? 0])),
  }
  const authorized = Array.from(new Set([...recent.value, ...preferences.bookmarks, ...paths]))
  void request('save', {
    folders: directories.value, recent: authorized,
    preferences: { ...preferences, session, positions: Object.fromEntries(
      authorized.filter(path => path in preferences.positions).map(path => [path, preferences.positions[path]]),
    ), history: recent.value },
  }).catch(error => { alert.value = errorText(error) })
}

async function refreshShelf() {
  const examples = await request<ShelfEntry[]>('list', sampleFolder)
  rootEntries.value = [
    ...directories.value.map(path => ({ path, name: fileName(path), directory: true })),
    ...examples,
  ]
  await Promise.all([...expanded].map(async path => { children[path] = await request('list', path) }))
}

type MenuAction = { label: string; run: () => void; danger?: boolean }
const contextMenu = ref<{ x: number; y: number; items: MenuAction[] }>()
const trashDialog = ref<HTMLDialogElement>()
const trashTarget = ref<ShelfEntry>()
const deleting = ref(false)

function openMenu(event: MouseEvent, entry?: ShelfEntry) {
  popover.value = null
  const items: MenuAction[] = []
  if (entry) {
    const label = entry.directory ? (expanded.has(entry.path) ? '收起文件夹' : '展开文件夹') : '打开文档'
    items.push({ label, run: () => selectEntry(entry) })
    if (!entry.directory)
      items.push({ label: preferences.bookmarks.includes(entry.path) ? '取消收藏' : '收藏到珍笺', run: () => toggleBookmark(entry.path) })
    if (directories.value.includes(entry.path))
      items.push({ label: '从藏笺移除', run: () => removeFromShelf(entry, false) })
    if (isDesktop) items.push({
      label: entry.directory ? '删除文件夹…' : '删除文档…', danger: true,
      run: () => {
        trashTarget.value = entry
        trashDialog.value?.showModal()
      },
    })
  } else {
    const target = event.target
    const field = target instanceof HTMLTextAreaElement || target instanceof HTMLInputElement ? target : null
    if (field === editor.value) {
      items.push({ label: '撤销', run: () => moveHistory(false) }, { label: '重做', run: () => moveHistory(true) })
    }
    if (field && !field.readOnly) {
      items.push({ label: '剪切', run: () => document.execCommand('cut') },
        { label: '粘贴', run: () => isDesktop ? perform(async () => { await request('paste') }) : document.execCommand('paste') })
    }
    items.push({ label: '复制', run: () => document.execCommand('copy') },
      { label: '全选', run: () => {
        if (field) field.select()
        else window.getSelection()?.selectAllChildren(article.value ?? document.body)
      } })
  }
  contextMenu.value = {
    x: Math.max(4, Math.min(event.clientX, window.innerWidth - 186)),
    y: Math.max(4, Math.min(event.clientY, window.innerHeight - items.length * 36 - 18)), items,
  }
}

async function removeFromShelf(entry: ShelfEntry, trash: boolean) {
  const affected = (path: string) => path === entry.path || (entry.directory && path.startsWith(entry.path + '/'))
  const keep = (path: string) => !affected(path)
  if (trash) {
    directories.value = directories.value.filter(keep)
    recent.value = recent.value.filter(keep)
    preferences.bookmarks = preferences.bookmarks.filter(keep)
    for (const tab of [...tabs.value].reverse()) {
      if (affected(tab.path)) await removeTab(tab.path)
    }
  } else {
    directories.value = directories.value.filter(path => path !== entry.path)
  }
  for (const path of expanded) if (affected(path)) expanded.delete(path)
  for (const path of Object.keys(children)) {
    if (affected(path)) delete children[path]
    else if (trash) children[path] = children[path].filter(item => keep(item.path))
  }
  rootEntries.value = rootEntries.value.filter(item => trash ? keep(item.path) : item.path !== entry.path)
  saveSettings()
  await filterShelf()
}

async function confirmTrash() {
  const entry = trashTarget.value
  if (!entry || deleting.value) return
  deleting.value = true
  await perform(async () => {
    const changed = tabs.value.find(tab => (tab.path === entry.path || tab.path.startsWith(entry.path + '/'))
      && (draftChanged(tab.path) || savingPath.value === tab.path))
    if (changed) throw new Error('请先保存或放弃「' + changed.name + '」的修改，再删除。')
    await request('trash', entry)
    await removeFromShelf(entry, true)
  })
  deleting.value = false
  trashDialog.value?.close()
}

async function selectEntry(entry: ShelfEntry) {
  if (!entry.directory) {
    await openPath(entry.path)
    return
  }
  if (expanded.has(entry.path)) {
    expanded.delete(entry.path)
    return
  }
  await perform(async () => {
    children[entry.path] = await request('list', entry.path)
    expanded.add(entry.path)
  })
}

async function chooseFolder() {
  await perform(async () => {
    const folder = await request<string | null>('chooseFolder')
    if (!folder) return
    const added = !directories.value.includes(folder) && folder !== sampleFolder
    if (added) {
      directories.value = [...directories.value, folder]
      await refreshShelf()
    }
    sidebar.value = true
    sidebarMode.value = 'library'
    if (folder !== sampleFolder) {
      children[folder] = await request('list', folder)
      expanded.add(folder)
    }
    if (added) showVerse('import')
    persist()
  })
}

async function filterShelf() {
  const generation = ++filterRun
  const query = filter.value.trim().toLocaleLowerCase()
  filteredFiles.value = []
  filtering.value = !!query
  if (!query) return

  try {
    const queue = [...rootEntries.value]
    const matches: ShelfEntry[] = []
    while (queue.length && generation === filterRun && matches.length < 100) {
      const entry = queue.shift()!
      if (entry.directory) {
        try {
          queue.push(...(children[entry.path] ?? await request<ShelfEntry[]>('list', entry.path)))
        } catch {
          // A moved or unreadable folder should not hide the remaining matches.
        }
      } else if (entry.name.toLocaleLowerCase().includes(query)) {
        matches.push(entry)
      }
    }
    if (generation === filterRun)
      filteredFiles.value = matches
  } finally {
    if (generation === filterRun)
      filtering.value = false
  }
}

async function perform(action: () => Promise<void>) {
  alert.value = ''
  try { await action() }
  catch (error) { alert.value = errorText(error) }
}

async function chooseFiles() {
  if (busy.value) return
  busy.value = true
  try {
    await perform(async () => {
      const documents = await request<ReaderDocument[]>('chooseFiles')
      if (documents.length)
        await openBatch(documents, !documents.some(document => directories.value.some(folder =>
          document.path.startsWith(folder + '/'))))
    })
  } finally {
    busy.value = false
  }
}

async function openBatch(documents: ReaderDocument[], quick: boolean) {
  const added = documents.some(doc => !tabs.value.some(tab => tab.path === doc.path))
  for (const document of documents)
    setTab(document)
  if (documents.length) {
    if (quick) sidebar.value = false
    await activate(documents[0].path)
    if (added) showVerse('open')
  }
}

function setTab(document: ReaderDocument) {
  const index = tabs.value.findIndex(tab => tab.path === document.path)
  if (index === -1)
    tabs.value.push(document)
  else if (tabs.value[index].revision !== document.revision)
    tabs.value[index] = document
}

async function openPath(path: string) {
  await perform(async () => {
    const document = tabs.value.find(tab => tab.path === path) ?? await request<ReaderDocument>('read', path)
    if (document) {
      await openBatch([document], false)
    }
  })
}

async function newDocument() {
  if (!isDesktop || !loaded.value) return
  const number = ++blankCount
  const path = 'draft:' + number
  const name = number === 1 ? '未命名.md' : '未命名 ' + number + '.md'
  setTab({ path, name, html: '', source: '', canEdit: true, revision: '', encoding: 'utf-8' })
  sourceTabs.add(path)
  quiet.value = false
  await activate(path, false)
  editor.value?.focus()
}

function pinClosingTab(element: Element) {
  const tab = element as HTMLElement
  tab.style.left = tab.offsetLeft + 'px'
  tab.style.width = tab.offsetWidth + 'px'
  tab.inert = true
}

const reducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)')
let pageMotion: Animation | undefined

watch([activePath, showSource], async ([path, source], [previous, wasSource]) => {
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

async function activate(path: string, track = true) {
  const generation = ++activation
  if (activePath.value !== path) {
    rememberPosition()
    clearVerse()
  }
  activePath.value = path
  if (showSource.value) {
    syncDraft(active.value)
    if (editing.value) closeSearch()
  }
  updateError.value = ''
  if (path && track && !isNewDocument(path))
    recent.value = [path, ...recent.value.filter(item => item !== path)].slice(0, 40)
  await nextTick()
  if (generation !== activation) return
  restoreView()
  if (isDesktop)
    void request('watch', path && !isNewDocument(path) ? path : null).catch(error => { updateError.value = errorText(error) })
  persist()
}

async function closeTab(path: string) {
  if (path === savingPath.value) return
  if (draftChanged(path)) {
    askToClose([path], false)
    return
  }
  await removeTab(path)
}

async function removeTab(path: string) {
  const index = tabs.value.findIndex(tab => tab.path === path)
  if (index === -1) return
  tabs.value.splice(index, 1)
  if (path === activePath.value)
    await activate(tabs.value[Math.min(index, tabs.value.length - 1)]?.path ?? '', false)
  sourceTabs.delete(path)
  sourcePositions.delete(path)
  drafts.delete(path)
  if (discardPath.value === path) discardPath.value = ''
}

async function askToClose(paths: string[], exit: boolean) {
  if (closeRequest.value || !paths.length) return
  closeRequest.value = { paths, exit }
  await nextTick()
  closeDialog.value?.showModal()
}

function cancelClose() {
  if (resolvingClose.value) return
  closeDialog.value?.close()
  closeRequest.value = undefined
}

async function resolveClose(save: boolean) {
  const decision = closeRequest.value
  if (!decision || resolvingClose.value || savingPath.value) return
  resolvingClose.value = true
  let target = decision.paths[0]
  try {
    if (save) {
      for (const path of decision.paths) {
        const savedPath = await saveSource(path)
        if (!savedPath) return
        if (path === target) target = savedPath
      }
    }
    if (decision.exit) {
      clearTimeout(saveTimer)
      saveSettings()
      await request('confirmExit')
    } else {
      await removeTab(target)
    }
  } catch (error) {
    alert.value = errorText(error)
  } finally {
    resolvingClose.value = false
    cancelClose()
  }
}

const rendering = ref(false)

async function toggleSource() {
  const path = activePath.value
  const doc = active.value
  if (!doc || rendering.value) return
  const draft = activeDraft.value
  if (showSource.value && draft && draftChanged(path)) {
    const text = draft.text
    rendering.value = true
    try {
      const html = await request<string>('previewDraft', { path: isNewDocument(path) ? null : path, source: text })
      if (active.value !== doc || draft !== activeDraft.value || draft.text !== text) return
      draft.preview = html
    } catch (error) {
      alert.value = errorText(error)
      return
    } finally {
      rendering.value = false
    }
  } else if (showSource.value && draft) {
    draft.preview = undefined
  }
  rememberPosition()
  const text = draft?.text ?? doc.source.replace(/\r\n?/g, '\n')
  const from = editor.value ?? reader.value
  const content = editor.value ?? article.value
  const line = from && content && from.scrollTop > 0 ? mapPosition(from, content, text) : 0
  if (showSource.value) {
    sourceTabs.delete(path)
  } else {
    sourceTabs.add(path)
    syncDraft(doc)
    closeSearch()
  }
  await nextTick()
  if (activePath.value !== path) return
  formatDocument()
  if (editor.value) {
    const rows = text.split('\n')
    const index = Math.min(Math.floor(line), rows.length - 1)
    const start = rows.slice(0, index).join('\n').length + (index ? 1 : 0)
    const caret = start + Math.floor((line - index) * rows[index].length)
    editor.value.setSelectionRange(caret, caret)
    editor.value.focus({ preventScroll: true })
  }
  const to = editor.value ?? reader.value
  const target = editor.value ?? article.value
  if (to && target) {
    to.scrollTop = line ? mapPosition(to, target, text, line) : 0
    rememberPosition()
    updateScroll()
    persist()
  }
}

const beforeEdit = new WeakMap<HTMLTextAreaElement, EditState>()

function rememberSelection(event: Event) {
  const field = event.target as HTMLTextAreaElement
  if (field.value === activeDraft.value?.text)
    beforeEdit.set(field, { text: field.value, start: field.selectionStart, end: field.selectionEnd })
}

function recordEdit(event: Event) {
  const field = event.target as HTMLTextAreaElement
  const draft = activeDraft.value
  if (!draft || (event as InputEvent).isComposing || field.value === draft.text) return
  const previous = beforeEdit.get(field)
  beforeEdit.delete(field)
  const caret = Math.min(field.selectionStart, draft.text.length)
  draft.undo.push(previous?.text === draft.text ? previous : { text: draft.text, start: caret, end: caret })
  // Bound retained text for large Markdown files.
  const limit = Math.min(150, Math.floor(16000000 / Math.max(1, draft.text.length)))
  if (draft.undo.length > limit) draft.undo.splice(0, draft.undo.length - Math.max(1, limit))
  draft.redo.length = 0
  draft.text = field.value
}

function moveHistory(redo: boolean) {
  const draft = activeDraft.value
  const field = editor.value
  if (!draft || !field || field.readOnly) return
  const previous = (redo ? draft.redo : draft.undo).pop()
  if (!previous) return
  const destination = redo ? draft.undo : draft.redo
  destination.push({ text: draft.text, start: field.selectionStart, end: field.selectionEnd })
  draft.text = previous.text
  field.value = previous.text
  field.focus()
  field.setSelectionRange(previous.start, previous.end)
}

function resetDraft(document: ReaderDocument, saved?: Draft) {
  const text = document.source.replace(/\r\n?/g, '\n')
  const history = saved?.text === text ? saved : { undo: [], redo: [] }
  drafts.set(document.path, { text, original: text, revision: document.revision, undo: history.undo, redo: history.redo })
}

function syncDraft(document: ReaderDocument | undefined) {
  if (!isDesktop || !document?.canEdit || draftChanged(document.path)) return
  if (drafts.get(document.path)?.revision !== document.revision)
    resetDraft(document)
}

async function discardDraft(path: string) {
  discardPath.value = ''
  const current = tabs.value.find(tab => tab.path === path)
  if (current) resetDraft(current)
  await perform(async () => {
    const document = await request<ReaderDocument>('read', path)
    setTab(document)
    resetDraft(document)
  })
  await nextTick()
  if (path === activePath.value) restoreView()
}

async function saveSource(path = activePath.value): Promise<string | null> {
  const draft = drafts.get(path)
  if (!draft || !draftChanged(path)) return path
  if (savingPath.value) return null
  savingPath.value = path
  alert.value = ''
  try {
    if (isNewDocument(path)) {
      const document = await request<ReaderDocument | null>('chooseSaveDocument', draft.text)
      if (!document) return null
      const index = tabs.value.findIndex(tab => tab.path === path)
      tabs.value.splice(index, 1, document)
      if (sourceTabs.has(path)) sourceTabs.add(document.path)
      sourceTabs.delete(path)
      sourcePositions.delete(path)
      resetDraft(document, draft)
      drafts.delete(path)
      if (activePath.value === path) {
        await activate(document.path)
        if (!closeRequest.value) editor.value?.focus()
      } else {
        recent.value = [document.path, ...recent.value.filter(item => item !== document.path)].slice(0, 40)
        persist()
      }
      return document.path
    }

    const document = await request<ReaderDocument>('saveDocument', { path, revision: draft.revision, source: draft.text })
    setTab(document)
    resetDraft(document, draft)
    if (activePath.value === path) {
      updateError.value = ''
      await nextTick()
      restoreView()
    }
    return document.path
  } catch (error) {
    alert.value = errorText(error)
    return null
  } finally {
    savingPath.value = ''
  }
}

function formatDocument() {
  headings.value = Array.from(article.value?.querySelectorAll<HTMLElement>('h1[id],h2[id],h3[id],h4[id],h5[id],h6[id]') ?? [])
    .map(heading => ({ id: heading.id, title: heading.textContent?.trim() ?? '', level: Number(heading.tagName[1]) }))
  for (const heading of article.value?.querySelectorAll<HTMLElement>('h1 + p') ?? []) {
    if (/^\d{4}\s*年\s*\d{1,2}\s*月\s*\d{1,2}\s*日$/.test(heading.textContent?.trim() ?? ''))
      heading.classList.add('document-date')
  }

  for (const image of article.value?.querySelectorAll('img') ?? []) {
    const showMissing = () => {
      const label = document.createElement('span')
      label.className = 'missing-image'
      label.textContent = '图片无法加载' + (image.alt ? ' · ' + image.alt : '')
      image.replaceWith(label)
    }
    image.addEventListener('load', updateScroll)
    image.addEventListener('error', showMissing, { once: true })
    if (image.complete && !image.naturalWidth) showMissing()
  }
  for (const math of article.value?.querySelectorAll<HTMLElement>('.math') ?? []) {
    if (math.querySelector('.katex')) continue
    const source = math.textContent?.trim() ?? ''
    const displayMode = math.tagName === 'DIV' || source.startsWith('\\[') || source.startsWith('$$')
    const expression = source.replace(/^(?:\\\(|\\\[|\$\$?)/, '').replace(/(?:\\\)|\\\]|\$\$?)$/, '')
    katex.render(expression, math, { displayMode, throwOnError: false, trust: false, strict: 'ignore' })
  }
  for (const code of article.value?.querySelectorAll<HTMLElement>('pre > code') ?? []) {
    const lang = [...code.classList].find(name => name.startsWith('language-'))?.slice(9)
    if (lang && hljs.getLanguage(lang) && !code.dataset.highlighted)
      hljs.highlightElement(code)

    const pre = code.parentElement!
    if (pre.parentElement?.classList.contains('code-block')) continue
    const wrapper = document.createElement('div')
    wrapper.className = 'code-block'
    pre.before(wrapper)
    const button = document.createElement('button')
    button.type = 'button'
    button.textContent = '复制'
    button.addEventListener('click', async () => {
      try {
        await navigator.clipboard.writeText(code.textContent ?? '')
        button.textContent = '已复制'
      } catch {
        const field = document.createElement('textarea')
        field.value = code.textContent ?? ''
        wrapper.append(field)
        field.select()
        button.textContent = document.execCommand('copy') ? '已复制' : '复制失败'
        field.remove()
      }
    })
    wrapper.append(button, pre)
  }
  for (const table of article.value?.querySelectorAll('table') ?? []) {
    if (table.parentElement?.classList.contains('table-scroll')) continue
    const wrapper = document.createElement('div')
    wrapper.className = 'table-scroll'
    table.before(wrapper)
    wrapper.append(table)
  }
}

function updateScroll() {
  const element = editor.value ?? reader.value
  if (!element) return
  const range = element.scrollHeight - element.clientHeight
  progress.value = range > 0 ? Math.round(element.scrollTop * 100 / range) : active.value ? 100 : 0
  const baseline = element.getBoundingClientRect().top + 88
  let current = headings.value[0]?.id ?? ''
  for (const heading of headings.value) {
    if ((document.getElementById(heading.id)?.getBoundingClientRect().top ?? Infinity) > baseline)
      break
    current = heading.id
  }
  currentHeading.value = current
}

function onScroll() {
  updateScroll()
  rememberPosition()
  persist()
}

function jump(id: string) {
  const heading = document.getElementById(id)
  if (heading && article.value?.contains(heading))
    heading.scrollIntoView({ block: 'start', behavior: 'instant' })
}

async function followLink(event: MouseEvent) {
  const link = (event.target as HTMLElement).closest('a')
  if (!link) return
  event.preventDefault()
  const href = link.getAttribute('href') ?? ''
  await perform(async () => {
    if (href.startsWith('#')) {
      jump(decodeURIComponent(href.slice(1)))
    } else if (href.startsWith('chisu://document/')) {
      const url = new URL(href)
      const linked = await request<ReaderDocument>('readLink', url.pathname.slice(1))
      if (!linked) return
      await openBatch([linked], false)
      if (url.hash) jump(decodeURIComponent(url.hash.slice(1)))
    } else if (/^https?:\/\//i.test(href)) {
      await request('externalLink', href)
    } else {
      alert.value = '无法打开此链接。相对文档链接需要指向当前藏笺或文件所在目录中的 Markdown。'
    }
  })
}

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

async function refreshDocument() {
  const current = active.value
  if (!current || isNewDocument(current.path) || refreshing.value) return
  refreshing.value = true
  try {
    const updated = await request<ReaderDocument | null>('refresh', { path: current.path, revision: current.revision })
    if (active.value !== current) return
    updateError.value = ''
    if (!updated) return

    const section = currentHeading.value
    const oldTop = scrollPosition()
    const oldSection = document.getElementById(section)?.getBoundingClientRect().top
    setTab(updated)
    if (showSource.value) syncDraft(updated)
    await nextTick()
    if (active.value?.path !== current.path) return
    formatDocument()
    const newSection = document.getElementById(section)?.getBoundingClientRect().top
    reader.value?.scrollTo({ top: oldTop + (oldSection !== undefined && newSection !== undefined ? newSection - oldSection : 0) })
    updateScroll()
    if (searchTerm.value) buildSearch()
  } catch (error) {
    if (active.value?.path === current.path)
      updateError.value = errorText(error) + ' 已保留上次读取的正文。'
  } finally {
    refreshing.value = false
  }
}

function toggleBookmark(path = activePath.value) {
  if (!path || isNewDocument(path)) return
  preferences.bookmarks = preferences.bookmarks.includes(path)
    ? preferences.bookmarks.filter(item => item !== path)
    : [path, ...preferences.bookmarks]
  if (preferences.bookmarks.includes(path)) showVerse('bookmark')
  else clearVerse()
  persist()
}

function toggleGlossary() {
  popover.value = popover.value === 'glossary' ? null : 'glossary'
  preferences.glossarySeen = true
  persist()
}

function toggleQuiet() {
  quiet.value = !quiet.value
  popover.value = null
  if (quiet.value) closeSearch()
  void nextTick(updateScroll)
}

function shortcuts(event: KeyboardEvent) {
  launching.value = false
  if (closeRequest.value || trashDialog.value?.open) return
  if (contextMenu.value) {
    contextMenu.value = undefined
    if (event.key === 'Escape') return
  }
  if (event.key === 'Escape') {
    if (popover.value) popover.value = null
    else if (searchOpen.value) closeSearch()
    else if (showSyntax.value) syntaxOpen.value = false
    else if (quiet.value) toggleQuiet()
    return
  }
  if (!(event.metaKey || event.ctrlKey)) return
  const key = event.key.toLowerCase()
  if (editing.value && !event.altKey && !event.isComposing && (key === 'z' || key === 'y')) {
    if (event.target instanceof HTMLInputElement) return
    event.preventDefault()
    moveHistory(key === 'y' || event.shiftKey)
    return
  }
  if (key === 'n' && isDesktop) {
    event.preventDefault()
    if (!event.repeat) void newDocument()
  } else if (event.key.toLowerCase() === 's' && activeDraft.value) {
    event.preventDefault()
    void saveSource()
  } else if (event.key.toLowerCase() === 'f' && active.value && !editing.value) {
    event.preventDefault()
    void showSearch()
  } else if (event.key.toLowerCase() === 'o' && isDesktop) {
    event.preventDefault()
    void (event.shiftKey ? chooseFolder() : chooseFiles())
  }
}

const stopListening = subscribe(message => {
  if (message.eventName === 'exitRequested')
    askToClose(tabs.value.filter(tab => draftChanged(tab.path)).map(tab => tab.path), true)
  if (message.eventName === 'open' && message.documents?.length)
    void openBatch(message.documents, !message.documents.some(document => directories.value.some(folder =>
      document.path.startsWith(folder + '/'))))
  if (message.text) alert.value = message.text
})

onMounted(async () => {
  window.addEventListener('keydown', shortcuts)
  await perform(async () => {
    const startup = await request<Startup>('initialize')
    sampleFolder = startup.sampleFolder
    directories.value = startup.directories
    const saved = startup.settings.preferences
    Object.assign(preferences, saved)
    if (preferences.poetry && !startup.startDocuments.length && !reducedMotion.matches) {
      launching.value = true
      launchTimer = window.setTimeout(() => { launching.value = false }, 1200)
    }
    recent.value = (saved as { history?: string[] } | undefined)?.history ?? startup.settings.recent ?? []
    await refreshShelf()
    for (const label of ['随笔', '笔记']) {
      const folder = rootEntries.value.find(entry => entry.name === label && entry.path.startsWith(sampleFolder + '/'))
      if (folder) {
        children[folder.path] = await request('list', folder.path)
        expanded.add(folder.path)
      }
    }
    const session = saved?.session
    const paths = session?.paths ?? (startup.startDocuments.length ? [] : [startup.samplePath, startup.notesPath])
    const incoming = new Map(startup.startDocuments.map(doc => [doc.path, doc]))
    const missing: string[] = []
    for (const path of new Set(paths)) {
      try {
        const doc = incoming.get(path) ?? await request<ReaderDocument>('read', path)
        setTab(doc)
        if (session?.sourcePaths.includes(path) && !incoming.has(path))
          sourceTabs.add(doc.path)
        sourcePositions.set(doc.path, session?.sourcePositions[path] ?? 0)
      } catch {
        missing.push(fileName(path))
      }
    }
    if (startup.startDocuments.length) {
      await openBatch(startup.startDocuments, true)
    } else {
      const restored = tabs.value.find(tab => tab.path === session?.active)
      await activate(restored?.path ?? tabs.value[0]?.path ?? '', false)
    }
    loaded.value = true
    saveSettings()
    const notices = [...startup.launchErrors]
    if (missing.length) notices.push('无法恢复文档：' + missing.join('、'))
    if (notices.length) alert.value = notices.join(' ')
    await request('ready')
    if (isDesktop) refreshTimer = window.setInterval(refreshDocument, 1250)
  })
})

onBeforeUnmount(() => {
  clearVerse()
  clearTimeout(launchTimer)
  window.removeEventListener('keydown', shortcuts)
  stopListening()
  clearInterval(refreshTimer)
  if (saveTimer) clearTimeout(saveTimer)
})
</script>

<template>
  <div class="app" @contextmenu.prevent="openMenu($event)" @pointerdown="contextMenu = undefined; launching = false" @wheel.passive="launching = false" :data-theme="preferences.theme" :class="{ 'no-sidebar': !sidebar || quiet, 'no-outline': !showOutline && !showSyntax, 'with-syntax': showSyntax, quiet }">
    <div v-if="launching && !alert" class="verse-launch" aria-hidden="true">
      <div class="verse-stamp"></div>
      <span>{{ jianyu.launch.verse }}</span>
    </div>
    <header class="topbar">
      <div class="bar-left">
        <button class="icon-button" :class="{ pressed: sidebar && !quiet }" :aria-label="sidebar ? '收起藏笺' : '显示藏笺'" :aria-pressed="sidebar && !quiet" @click="quiet ? toggleQuiet() : sidebar = !sidebar"><PanelLeft /></button>
        <button class="icon-button" aria-label="打开文档 ⌘O" :disabled="!isDesktop || busy" @click="chooseFiles"><FolderOpen /></button>
        <button class="icon-button" aria-label="新建空白文档 ⌘N" :disabled="!isDesktop || !loaded" @click="newDocument"><FilePlus2 /></button>
      </div>
      <TransitionGroup tag="div" name="tab" class="tabs" aria-label="已打开的文档" @before-leave="pinClosingTab">
        <div v-for="tab in tabs" :key="tab.path" class="tab" :class="{ active: activePath === tab.path }">
          <button class="tab-label" :title="isNewDocument(tab.path) ? '尚未保存' : tab.path" :aria-current="activePath === tab.path ? 'page' : undefined" @click="activate(tab.path)"><FileText /><span>{{ tab.name }}</span><span v-if="draftChanged(tab.path)" class="draft-dot" aria-label="有未保存的修改"></span></button>
          <button class="tab-close" :title="'关闭 ' + tab.name" :aria-label="'关闭 ' + tab.name" @click="closeTab(tab.path)"><X /></button>
        </div>
      </TransitionGroup>
      <div class="toolbar">
        <button v-if="quiet" class="icon-button" aria-label="退出静阅" @click="toggleQuiet"><Minimize /></button>
        <template v-else>
          <button class="icon-button" aria-label="搜索文档内容 ⌘F" :disabled="!active || editing" @click="showSearch"><Search /></button>
          <button class="icon-button" type="button" :aria-label="showSource ? '返回排版视图' : '编辑 Markdown 原文'" :aria-pressed="showSource"
            :disabled="typeof active?.source !== 'string' || rendering" @click="toggleSource"><BookOpen v-if="showSource" /><FilePenLine v-else /></button>
          <button class="icon-button" :aria-label="showSyntax ? '收起 Markdown 语法说明' : '查看 Markdown 语法说明'"
            :aria-expanded="showSyntax" @click="syntaxOpen = !syntaxOpen"><CircleHelp /></button>
          <button class="icon-button" aria-label="笺衣 · 调整排版与主题" :aria-expanded="popover === 'appearance'" @click="popover = popover === 'appearance' ? null : 'appearance'"><Palette /></button>
          <button class="icon-button" aria-label="进入静阅，隐藏侧栏" :disabled="!active" @click="toggleQuiet"><Maximize /></button>
          <button class="icon-button outline-toggle" :aria-label="showOutline ? '收起篇目' : '显示篇目目录'" :aria-pressed="showOutline" :disabled="showSource" @click="preferences.outline = !showOutline; syntaxOpen = false; persist()"><PanelRight /></button>
        </template>
      </div>
    </header>

    <div class="left-rail" :inert="!sidebar || quiet">
      <aside class="sidebar">
        <div class="brand"><span class="seal"><Mail /></span><span class="wordmark">尺素</span><span class="latin">CHISU</span></div>
        <button class="glossary-entry" :class="{ seen: preferences.glossarySeen && popover !== 'glossary' }" :aria-expanded="popover === 'glossary'" @click="toggleGlossary">
          <span class="glossary-icon"><BookOpen /><span>?</span></span><span>笺语释义</span><ChevronRight class="entry-arrow" />
        </button>
        <nav class="side-nav" aria-label="阅读记录">
          <button :class="{ selected: sidebarMode === 'recent' }" @click="sidebarMode = sidebarMode === 'recent' ? 'library' : 'recent'"><Clock3 />旧笺</button>
          <button :class="{ selected: sidebarMode === 'saved' }" @click="sidebarMode = sidebarMode === 'saved' ? 'library' : 'saved'"><Bookmark />珍笺</button>
        </nav>
        <div class="shelf">
          <div class="shelf-heading">
            <button v-if="sidebarMode !== 'library'" class="text-button" @click="sidebarMode = 'library'">‹ 藏笺</button>
            <strong>{{ sidebarMode === 'library' ? '藏笺' : sidebarMode === 'recent' ? '旧笺' : '珍笺' }}</strong>
            <div v-if="sidebarMode === 'library'" class="shelf-actions">
              <button class="icon-button" title="筛选文件名" aria-label="筛选文件名" @click="filterOpen = !filterOpen; filter = ''; filterShelf()"><Search /></button>
              <button class="icon-button" title="刷新藏笺" aria-label="刷新藏笺" @click="perform(refreshShelf)"><RotateCw /></button>
              <button class="icon-button" title="添加文件夹 ⇧⌘O" aria-label="添加文件夹" :disabled="!isDesktop" @click="chooseFolder"><Plus /></button>
            </div>
            <button v-else-if="sidebarMode === 'recent' && recent.length" class="text-button clear-recent" @click="recent = []; persist()">清空</button>
          </div>
          <input v-if="sidebarMode === 'library' && filterOpen" v-model="filter" class="file-filter" placeholder="筛选文件名" aria-label="筛选文件名" @input="filterShelf">
          <div class="shelf-content">
            <template v-if="sidebarMode === 'library'">
              <p v-if="filter.trim() && (filtering || !filteredFiles.length)" class="shelf-empty">{{ filtering ? '正在查找…' : '没有匹配的文档' }}</p>
              <ShelfTree @menu="openMenu" :entries="filter.trim() ? filteredFiles : rootEntries" :expanded="expanded" :children="children" :selected="activePath" @select="selectEntry" :bookmarks="preferences.bookmarks" @bookmark="toggleBookmark" />
            </template>
            <template v-else>
              <button v-for="path in sidebarMode === 'recent' ? recent : preferences.bookmarks" :key="path" class="tree-row history-row" :class="{ selected: activePath === path }" :title="path" @click="openPath(path)"><FileText /><span>{{ fileName(path) }}</span></button>
              <p v-if="!(sidebarMode === 'recent' ? recent : preferences.bookmarks).length" class="shelf-empty">{{ sidebarMode === 'recent' ? '暂无阅读记录' : '还没有收藏的文档' }}</p>
            </template>
          </div>
        </div>
        <button class="sidebar-settings" @click="popover = popover === 'appearance' ? null : 'appearance'"><Settings />设置</button>
      </aside>
    </div>

    <main class="reading-pane">
      <div v-if="searchOpen" class="find-bar" role="search">
        <Search /><input ref="searchInput" v-model="searchTerm" placeholder="在当前文档查找" aria-label="在当前文档查找" @input="buildSearch" @keydown.enter.prevent="moveMatch($event.shiftKey ? -1 : 1)">
        <span aria-live="polite">{{ searchMatches ? (matchIndex + 1) + ' / ' + searchMatches : searchTerm ? '无匹配' : '' }}</span>
        <button class="icon-button" aria-label="上一个匹配" @click="moveMatch(-1)"><ChevronUp /></button><button class="icon-button" aria-label="下一个匹配" @click="moveMatch(1)"><ChevronDown /></button>
        <button class="icon-button" aria-label="关闭搜索" @click="closeSearch"><X /></button>
      </div>
      <div v-if="alert || updateError" class="notice" role="status"><span>{{ alert || updateError }}</span><button class="icon-button" aria-label="关闭提示" @click="alert = ''; updateError = ''"><X /></button></div>
      <div v-if="showSource && active && !quiet" class="source-actions">
        <template v-if="activeDraft">
          <span role="status">{{ isNewDocument(active.path) ? '尚未保存' : active.revision !== activeDraft.revision ? '磁盘文件已更改，草稿仍保留' : draftChanged(active.path) ? '有未保存的修改' : 'Markdown 原文 · 可编辑' }}</span>
          <template v-if="discardPath === active.path">
            <button @click="discardPath = ''">继续编辑</button>
            <button @click="discardDraft(active.path)">确认放弃</button>
          </template>
          <template v-else>
            <button v-if="draftChanged(active.path) && !isNewDocument(active.path)" :disabled="savingPath === active.path" class="icon-button" aria-label="放弃修改" @click="discardPath = active.path"><Undo2 /></button>
            <button class="icon-button save-source" :disabled="!draftChanged(active.path) || !!savingPath" @click="saveSource()" :aria-label="savingPath === active.path ? '保存中…' : '保存文档 ⌘S'"><Save /></button>
          </template>
        </template>
        <span v-else>Markdown 原文 · 只读</span>
      </div>
      <div ref="reader" class="reader-scroll" @scroll.passive="onScroll" @scrollend="saveSettings">
        <textarea v-if="active && showSource && activeDraft" :key="'editor:' + active.path" ref="editor" @scroll.passive="onScroll" @scrollend="saveSettings"
          :placeholder="preferences.poetry && isNewDocument(activePath) ? jianyu.newDocument.verse : undefined"
          :value="activeDraft.text" @beforeinput="rememberSelection" @input="recordEdit" @compositionend="recordEdit" class="document source-document source-editor" :style="readingStyle"
          aria-label="编辑 Markdown 原文" :readonly="savingPath === active.path" spellcheck="false"></textarea>
        <pre v-else-if="active && showSource" :key="active.path" ref="article" class="document source-document"
          :style="readingStyle" aria-label="Markdown 原文" v-text="active.source"></pre>
        <article v-else-if="active" :key="'rendered:' + active.path" ref="article" class="document"
          :style="readingStyle"
          v-html="activeDraft?.preview ?? active.html" @click="followLink" />
        <div v-else class="empty">
          <div v-if="loaded && preferences.poetry" class="verse-home">
            <div class="verse-stamp"></div>
            <h1>{{ jianyu.home.verse }}</h1>
            <p>唐 · {{ jianyu.home.author }}《{{ jianyu.home.work }}》</p>
          </div>
          <template v-else>
          <div class="seal"><Mail /></div><h1>尺素</h1>
          <p>{{ loaded ? '打开一份 Markdown，或从藏笺继续阅读。' : '正在打开尺素…' }}</p>
          </template>
          <div v-if="loaded" class="empty-actions">
            <button :disabled="!isDesktop" @click="newDocument"><FilePlus2 />新建文档</button>
            <button :disabled="!isDesktop" @click="chooseFiles"><FileText />打开文件</button>
            <button :disabled="!isDesktop" @click="chooseFolder"><FolderOpen />打开文件夹</button>
            <button @click="sidebar = true; sidebarMode = 'recent'"><Clock3 />旧笺</button>
          </div>
        </div>
      </div>
    </main>

    <div class="right-rail" :inert="!showSyntax && !showOutline">
      <aside :inert="!showSyntax" class="outline syntax-help" aria-label="Markdown 语法说明">
        <div class="outline-header">
          <strong>Markdown 语法</strong>
          <button class="icon-button" aria-label="关闭语法说明" title="关闭语法说明" @click="syntaxOpen = false"><X /></button>
        </div>
        <section v-for="[name, description, example] in syntaxExamples" :key="name">
          <strong>{{ name }}</strong>
          <p>{{ description }}</p>
          <pre><code>{{ example }}</code></pre>
        </section>
      </aside>
      <aside :inert="!showOutline" class="outline" aria-label="篇目">
        <div class="outline-header"><List /><strong>篇目</strong></div>
        <nav v-if="headings.length" class="outline-items" aria-label="章节目录">
          <button v-for="heading in headings" :key="heading.id" :class="{ current: heading.id === currentHeading }"
            :style="{ '--level': heading.level - 1 }" :aria-current="heading.id === currentHeading ? 'location' : undefined" @click="jump(heading.id)">{{ heading.title }}</button>
        </nav>
        <p v-else class="outline-empty">{{ active ? '本文没有章节标题' : '打开文档后显示章节' }}</p>
      </aside>
    </div>

    <footer class="statusbar">
      <div v-if="verseNotice && !alert && !updateError && !savingPath" :key="verseNotice"
        class="verse-notice" :class="{ floating: verseNotice !== 'open', collected: verseNotice === 'bookmark' }" role="status">
        <strong v-if="verseNotice === 'bookmark'">已收入珍笺</strong>
        <strong v-if="verseNotice === 'import'">已添加到藏笺</strong>
        {{ jianyu[verseNotice].verse }}
      </div>
      <span class="status-name" :title="isNewDocument(activePath) ? '尚未保存' : active?.path">{{ active?.name ?? '' }}</span>
      <template v-if="active">
        <button v-if="!isNewDocument(activePath)" class="icon-button bookmark-button" :class="{ pressed: isBookmarked }" :aria-pressed="isBookmarked" :aria-label="isBookmarked ? '取消收藏' : '收藏当前文档'" :title="isBookmarked ? '取消收藏' : '收藏当前文档'" @click="toggleBookmark()"><Bookmark /></button>
        <span>{{ active.encoding.toUpperCase() }}</span><span class="progress">{{ progress }}%</span>
      </template>
    </footer>

    <div v-if="contextMenu" class="context-menu" :style="{ left: contextMenu.x + 'px', top: contextMenu.y + 'px' }"
      @pointerdown.stop @mousedown.prevent @contextmenu.prevent.stop>
      <button v-for="item in contextMenu.items" :key="item.label" :class="{ danger: item.danger }"
        @click="contextMenu = undefined; item.run()">{{ item.label }}</button>
    </div>
    <dialog ref="trashDialog" class="close-dialog" @cancel="deleting && $event.preventDefault()" @contextmenu.prevent.stop>
      <template v-if="trashTarget">
        <h2>将「{{ trashTarget.name }}」移到废纸篓？</h2>
        <p>{{ trashTarget.path }}</p>
        <p v-if="trashTarget.directory">整个文件夹及其中的所有内容都会一起移动，包括藏笺里未显示的文件。</p>
        <div class="close-actions">
          <button autofocus :disabled="deleting" @click="trashDialog?.close()">取消</button>
          <button class="save-source" :disabled="deleting" @click="confirmTrash">移到废纸篓</button>
        </div>
      </template>
    </dialog>
    <dialog ref="closeDialog" class="close-dialog" aria-labelledby="close-title" @cancel.prevent="cancelClose">
      <template v-if="closeRequest">
        <h2 id="close-title">要保存文档吗？</h2>
        <p>{{ closeRequest.paths.length === 1
          ? '「' + tabs.find(tab => tab.path === closeRequest?.paths[0])?.name + '」尚未保存。'
          : '还有 ' + closeRequest.paths.length + ' 份文档尚未保存。' }}</p>
        <div class="close-actions">
          <button autofocus :disabled="resolvingClose" @click="cancelClose">取消</button>
          <button :disabled="resolvingClose || !!savingPath" @click="resolveClose(false)">不保存</button>
          <button class="save-source" :disabled="resolvingClose || !!savingPath" @click="resolveClose(true)">{{ closeRequest.paths.length === 1 ? '保存' : '全部保存' }}</button>
        </div>
      </template>
    </dialog>

    <div v-if="popover" class="dismiss-layer" @click="popover = null"></div>
    <section v-if="popover === 'glossary'" class="popover glossary-popover" aria-label="尺素用语">
      <header><h2>尺素用语</h2><button class="icon-button" aria-label="关闭尺素用语" @click="popover = null"><X /></button></header>
      <dl><div v-for="[term, definition] in glossary" :key="term"><dt>{{ term }}</dt><dd>{{ definition }}</dd></div></dl>
    </section>
    <section v-if="popover === 'appearance'" class="popover appearance-popover" aria-label="笺衣 · 主题与排版">
      <header><h2>笺衣</h2><button class="icon-button" aria-label="关闭笺衣" @click="popover = null"><X /></button></header>
      <label class="verse-option"><input v-model="preferences.poetry" type="checkbox" @change="saveSettings">笺语 · 显示诗词与启动动画</label>
      <div class="theme-switch"><button :aria-pressed="preferences.theme === 'paper'" @click="preferences.theme = 'paper'; persist()">素白</button><button :aria-pressed="preferences.theme === 'night'" @click="preferences.theme = 'night'; persist()">墨夜</button></div>
      <label>正文字号 <output>{{ preferences.fontSize }} px</output><input v-model.number="preferences.fontSize" type="range" min="14" max="26" @input="persist"></label>
      <label>正文宽度 <output>{{ preferences.width }} px</output><input v-model.number="preferences.width" type="range" min="520" max="1100" step="10" @input="persist"></label>
    </section>
  </div>
</template>
