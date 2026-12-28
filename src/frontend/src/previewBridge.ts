import type { Command, ReaderDocument, ShelfEntry, Startup } from './protocol'

/** 离线预览读取打包样例，偏好只存于当前浏览器。 */
interface Preview {
  sampleFolder: string
  samplePath: string
  notesPath: string
  directories: Record<string, ShelfEntry[]>
  documents: Record<string, ReaderDocument>
  links: Record<string, string>
}

let preview: Promise<Preview> | undefined

export async function previewRequest(command: Command, value: unknown) {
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
