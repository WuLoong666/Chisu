import { reactive, ref } from 'vue'
import { request, type ShelfEntry, type Startup } from '../bridge'

/** 管理藏笺目录、已展开节点和文件名筛选结果。 */
export function useLibrary() {
  const rootEntries = ref<ShelfEntry[]>([])
  const directories = ref<string[]>([])
  const children = reactive<Record<string, ShelfEntry[]>>({})
  const expanded = reactive(new Set<string>())
  const filterOpen = ref(false)
  const filter = ref('')
  const filteredFiles = ref<ShelfEntry[]>([])
  const filtering = ref(false)
  let sampleFolder = ''
  let filterRun = 0
  const fileName = (path: string) => path.split('/').at(-1) ?? path

  async function refreshShelf() {
    const examples = await request('list', sampleFolder)
    rootEntries.value = [
      ...directories.value.map(path => ({ path, name: fileName(path), directory: true })),
      ...examples,
    ]
    await Promise.all([...expanded].map(async path => { children[path] = await request('list', path) }))
  }

  async function filterShelf() {
    // 输入变化后，旧查询即使更晚完成也不能覆盖新结果。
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
            queue.push(...(children[entry.path] ?? await request('list', entry.path)))
          } catch {
            // 跳过已移动或无法读取的目录，继续检索其余文档。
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

  async function initializeShelf(startup: Startup) {
    sampleFolder = startup.sampleFolder
    directories.value = startup.directories
    await refreshShelf()
    for (const label of ['随笔', '笔记']) {
      const folder = rootEntries.value.find(entry => entry.name === label && entry.path.startsWith(sampleFolder + '/'))
      if (folder) {
        children[folder.path] = await request('list', folder.path)
        expanded.add(folder.path)
      }
    }
  }

  async function addFolder(folder: string) {
    const added = !directories.value.includes(folder) && folder !== sampleFolder
    if (added) {
      directories.value = [...directories.value, folder]
      await refreshShelf()
    }
    return added
  }

  async function expandFolder(folder: string) {
    if (folder !== sampleFolder) {
      children[folder] = await request('list', folder)
      expanded.add(folder)
    }
  }

  return {
    rootEntries, directories, children, expanded, filterOpen, filter, filteredFiles, filtering,
    fileName, initializeShelf, refreshShelf, filterShelf, addFolder, expandFolder,
  }
}
