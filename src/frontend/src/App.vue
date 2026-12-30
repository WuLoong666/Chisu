<script setup lang="ts">
import { useReadingView } from './composables/useReadingView'
import { useShelfActions } from './composables/useShelfActions'
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import {
  ChevronDown, ChevronUp, Clock3, FilePlus2, FileText, FolderOpen, Mail, Save, Search, Undo2, X,
} from 'lucide-vue-next'
import { useSession } from './composables/useSession'
import { useRecovery } from './composables/useRecovery'
import { useDocuments } from './composables/useDocuments'
import { useShortcuts } from './composables/useShortcuts'
import { useEditor } from './composables/useEditor'
import { usePageMotion } from './composables/usePageMotion'
import { useLibrary } from './composables/useLibrary'
import { useTabs } from './composables/useTabs'
import { useMarkdownDefault } from './composables/useMarkdownDefault'
import { useJianyu } from './composables/useJianyu'
import { jianyu } from './jianyu'
import { errorText } from './errors'
import ReaderToolbar from './components/ReaderToolbar.vue'
import { mapPosition } from './readingPosition'
import type { SearchHit } from './protocol'
import ReaderSidebar from './components/ReaderSidebar.vue'
import ReaderDialogs from './components/ReaderDialogs.vue'
import ReaderRail from './components/ReaderRail.vue'
import ReaderStatus from './components/ReaderStatus.vue'
import DocumentTabs from './components/DocumentTabs.vue'
import { isDesktop, request } from './bridge'

const glossary = [
  ['藏笺', '本地文件夹与文档'], ['旧笺', '最近阅读'], ['珍笺', '我的收藏'], ['展笺', '完整阅读界面'],
  ['篇目', '章节目录'], ['轻阅', '快速查看单个文件'], ['静阅', '沉浸式阅读'], ['笺衣', '主题与排版设置'],
]
const alert = ref('')
const tabState = useTabs()
const editorState = useEditor(tabState.activePath)
const library = useLibrary()
const sessionState = useSession(tabState, editorState, library, alert)
const { preferences, recent, loaded, persist, saveSettings, forgetUnavailable } = sessionState
const { tabs, activePath, active, unavailable } = tabState
const {
  showSource, activeDraft, editor, editing, isNewDocument,
  draftChanged, hasUnsavedDrafts, rememberSelection, recordEdit, moveHistory,
} = editorState
const { initializeShelf, refreshShelf } = library
const sidebar = ref(true)
const quiet = ref(false)
const syntaxOpen = ref(false)
const showSyntax = computed(() => syntaxOpen.value && !quiet.value)
const showOutline = computed(() => !showSyntax.value && preferences.outline && !quiet.value && !showSource.value)
const popover = ref<'glossary' | 'appearance' | null>(null)
const readingView = useReadingView(tabState, editorState, sessionState, alert)
const {
  reader, article, headings, currentHeading, progress, updateScroll, jump, searchOpen,
  searchTerm, searchMatches, matchIndex, showSearch, closeSearch, buildSearch, moveMatch, updateError, rendering,
  rememberPosition, restoreView, onScroll, toggleSource, refreshDocument,
} = readingView
let refreshTimer = 0
const readingStyle = computed(() => ({
  '--reading-size': preferences.fontSize + 'px',
  '--reading-width': preferences.width + 'px',
}))

const {
  defaultPending, defaultHandler, defaultHint, markdownDefault, refreshDefaultHandler,
} = useMarkdownDefault(alert)
const verses = useJianyu(preferences, loaded, quiet, alert, updateError)
const {
  launching, verseNotice, showLaunch,
} = verses
const { pending, busy: recovering, dialog: recoveryDialog, check, decide, clearForExit } =
  useRecovery(tabState, editorState, alert)
const confirmDiscard = ref(false)
const documents = useDocuments(tabState, editorState, library, sessionState, verses, {
  sidebar, quiet, alert, updateError, rememberPosition, restoreView, closeSearch, clearForExit,
})
const {
  savingPath, discardPath, closeDialog, closeRequest, resolvingClose, busy, exitBusy, settingsDialog,
  finishExit, perform, chooseFiles, openBatch, openPath, newDocument, activate, closeTab,
  cancelClose, resolveClose, discardDraft, saveSource,
} = documents

const {
  sidebarMode, contextMenu, trashDialog, trashTarget, deleting, openMenu, confirmTrash,
  selectEntry, chooseFolder, toggleBookmark, isBookmarked,
} = useShelfActions(tabState, editorState, sessionState, library, documents, verses, {
  sidebar, article, dismissPopover: () => { popover.value = null },
})

watch(hasUnsavedDrafts, dirty => {
  if (isDesktop) void request('draftsChanged', dirty).catch(error => { alert.value = errorText(error) })
}, { flush: 'sync' })

const dialogHandles = { settingsDialog, trashDialog, closeDialog }

const { reducedMotion } = usePageMotion(tabs, activePath, showSource, reader)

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
      const linked = await request('readLink', url.pathname.slice(1))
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

function toggleAppearance() {
  popover.value = popover.value === 'appearance' ? null : 'appearance'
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

const sidebarView = ref<InstanceType<typeof ReaderSidebar>>()
async function showShelfSearch() {
  if (quiet.value) toggleQuiet()
  sidebar.value = true
  popover.value = null
  closeSearch()
  sidebarMode.value = 'search'
  await nextTick()
  sidebarView.value?.focusSearch()
}

async function locate(path: string, hit?: SearchHit) {
  await openPath(path)
  if (!hit || activePath.value !== path) return
  const source = activeDraft.value?.text ?? active.value?.source.replace(/\r\n?/g, '\n') ?? ''
  if (source.slice(hit.offset, hit.offset + hit.match.length) !== hit.match) {
    alert.value = '内容已变化，请保存后重新寻笺。'
    return
  }
  if (!showSource.value && article.value) {
    searchTerm.value = hit.match
    searchOpen.value = true
    await nextTick()
    if (activePath.value !== path) return
    buildSearch()
    const blocks = Array.from(article.value?.querySelectorAll<HTMLElement>('[data-line]') ?? [])
    const block = blocks.reverse().find(node => Number(node.dataset.line) <= hit.line)
    const marks = Array.from(article.value?.querySelectorAll('mark[data-search]') ?? [])
    const local = marks.filter(mark => block?.contains(mark))
    const prefix = source.split('\n').slice(Number(block?.dataset.line ?? 0), hit.line).join('\n')
    const ordinal = prefix.toLowerCase().split(hit.match.toLowerCase()).length - 1
    if (local[ordinal]) {
      moveMatch(marks.indexOf(local[ordinal]))
      return
    }
    // 链接地址等语法在排版视图不可见，切到原文选中命中位置。
    closeSearch()
    await toggleSource()
  }
  if (activePath.value !== path || !editor.value) return
  editor.value.focus()
  editor.value.setSelectionRange(hit.offset, hit.offset + hit.match.length)
  editor.value.scrollTop = mapPosition(editor.value, editor.value, source, hit.line)
}

useShortcuts({
  blocked: () => !!(recoveryDialog.value?.open || exitBusy.value || settingsDialog.value?.open || closeRequest.value || trashDialog.value?.open),
  dismissLaunch: () => { launching.value = false },
  dismissMenu() {
    if (!contextMenu.value) return false
    contextMenu.value = undefined
    return true
  },
  escape() {
    if (popover.value) popover.value = null
    else if (searchOpen.value) closeSearch()
    else if (sidebarMode.value === 'search' && sidebar.value && !quiet.value) sidebarMode.value = 'library'
    else if (showSyntax.value) syntaxOpen.value = false
    else if (quiet.value) toggleQuiet()
  },
  editing, canSave: () => !!activeDraft.value, canSearch: () => !!active.value && !editing.value,
  moveHistory, newDocument, saveSource, showSearch, showShelfSearch, chooseFolder, chooseFiles,
})

onMounted(async () => {
  refreshDefaultHandler()
  window.addEventListener('focus', refreshDefaultHandler)
  await perform(async () => {
    const startup = await request('initialize')
    sessionState.restorePreferences(startup)
    if (preferences.poetry && !startup.startDocuments.length && !reducedMotion.matches) {
      showLaunch()
    }
    await initializeShelf(startup)
    const { session, missing } = await sessionState.restoreTabs(startup)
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
    await check()
    if (isDesktop) refreshTimer = window.setInterval(refreshDocument, 1250)
  })
})

onBeforeUnmount(() => {
  window.removeEventListener('focus', refreshDefaultHandler)
  clearInterval(refreshTimer)
})
</script>

<template>
  <div class="app" :inert="exitBusy" @contextmenu.prevent="openMenu($event)" @pointerdown="contextMenu = undefined; launching = false" @wheel.passive="launching = false" :data-theme="preferences.theme" :class="{ 'no-sidebar': !sidebar || quiet, 'no-outline': !showOutline && !showSyntax, 'with-syntax': showSyntax, quiet }">
    <div v-if="launching && !alert" class="verse-launch" aria-hidden="true">
      <div class="verse-stamp"></div>
      <span>{{ jianyu.launch.verse }}</span>
    </div>
    <ReaderToolbar :sidebar="sidebar" :quiet="quiet" :busy="busy" :loaded="loaded" :active="active"
      :editing="editing" :show-source="showSource" :rendering="rendering" :show-syntax="showSyntax"
      :show-outline="showOutline" :appearance="popover === 'appearance'" :default-hint="defaultHint"
      :default-handler="defaultHandler" :default-pending="defaultPending"
      @sidebar="quiet ? toggleQuiet() : sidebar = !sidebar" @open="chooseFiles" @new="newDocument"
      @quiet="toggleQuiet" @search="showSearch" @source="toggleSource" @syntax="syntaxOpen = !syntaxOpen"
      @default="markdownDefault(true)" @appearance="toggleAppearance"
      @outline="preferences.outline = !showOutline; syntaxOpen = false; persist()">
      <DocumentTabs :tabs="tabs" :active-path="activePath" :draft-changed="draftChanged"
        :is-new-document="isNewDocument" @activate="activate" @close="closeTab" />
    </ReaderToolbar>

    <ReaderSidebar ref="sidebarView" @locate="locate" v-model:mode="sidebarMode" :library="library" :sidebar="sidebar" :quiet="quiet"
      :glossary-seen="preferences.glossarySeen" :glossary-open="popover === 'glossary'"
      :recent="recent" :bookmarks="preferences.bookmarks" :unavailable="unavailable" :active-path="activePath"
      @glossary="toggleGlossary" @appearance="toggleAppearance" @refresh="perform(refreshShelf)"
      @folder="chooseFolder" @clear="recent = []; persist()" @open="openPath" @forget="forgetUnavailable"
      @menu="openMenu" @select="selectEntry" @bookmark="toggleBookmark" />

    <main class="reading-pane">
      <div v-if="searchOpen" class="find-bar" role="search">
        <Search /><input :ref="readingView.searchInput" v-model="searchTerm" placeholder="在当前文档查找" aria-label="在当前文档查找" @input="buildSearch" @keydown.enter.prevent="moveMatch($event.shiftKey ? -1 : 1)">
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
        <textarea v-if="active && showSource && activeDraft" :key="'editor:' + active.path" :ref="editorState.editor" @scroll.passive="onScroll" @scrollend="saveSettings"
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

    <ReaderRail :active="!!active" :show-syntax="showSyntax" :show-outline="showOutline" :headings="headings"
      :current-heading="currentHeading" @close-syntax="syntaxOpen = false" @jump="jump" />

    <button v-if="pending.length && !quiet" class="recovery-entry" @click="recoveryDialog?.showModal()">续笺 · {{ pending.length }}</button>
    <ReaderStatus :active="active" :unsaved="isNewDocument(activePath)" :progress="progress"
      :is-bookmarked="isBookmarked" :verse-notice="verseNotice" :hide-notice="!!(alert || updateError || savingPath)"
      @bookmark="toggleBookmark()" />

    <div v-if="contextMenu" class="context-menu" :style="{ left: contextMenu.x + 'px', top: contextMenu.y + 'px' }"
      @pointerdown.stop @mousedown.prevent @contextmenu.prevent.stop>
      <button v-for="item in contextMenu.items" :key="item.label" :class="{ danger: item.danger }"
        @click="contextMenu = undefined; item.run()">{{ item.label }}</button>
    </div>
    <dialog ref="recoveryDialog" class="close-dialog recovery" aria-labelledby="recovery-title"
      @cancel="recovering && $event.preventDefault()" @close="confirmDiscard = false">
      <h2 id="recovery-title">续笺</h2>
      <p>{{ confirmDiscard ? '放弃后将删除这些草稿，原文件不受影响。' : '上次离开时，尚有 ' + pending.length + ' 份未保存的书笺。' }}</p>
      <ul>
        <li v-for="item in pending" :key="item.id">
          <span>{{ item.name }}<small>{{ item.path ?? '未命名文档' }}</small></span>
          <time>{{ new Date(item.savedAt).toLocaleString('zh-CN') }}</time>
        </li>
      </ul>
      <div class="close-actions">
        <button :disabled="recovering" @click="confirmDiscard ? decide(false, activate) : confirmDiscard = true">{{ confirmDiscard ? '确认放弃' : '放弃草稿' }}</button>
        <button :disabled="recovering" @click="recoveryDialog?.close()">稍后处理</button>
        <button autofocus class="save-source" :disabled="recovering" @click="decide(true, activate)">恢复全部</button>
      </div>
    </dialog>
    <ReaderDialogs :handles="dialogHandles" :exit-busy="exitBusy" :deleting="deleting"
      :trash-target="trashTarget" :close-request="closeRequest" :tabs="tabs" :saving-path="savingPath"
      :resolving-close="resolvingClose" @exit="finishExit" @trash="confirmTrash"
      @cancel-close="cancelClose" @resolve-close="resolveClose" />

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
