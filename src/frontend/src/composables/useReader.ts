import { ref, type Ref } from 'vue'
import type { ReaderDocument } from '../bridge'
import hljs from 'highlight.js/lib/core'
import bash from 'highlight.js/lib/languages/bash'
import csharp from 'highlight.js/lib/languages/csharp'
import javascript from 'highlight.js/lib/languages/javascript'
import json from 'highlight.js/lib/languages/json'
import python from 'highlight.js/lib/languages/python'
import sql from 'highlight.js/lib/languages/sql'
import typescript from 'highlight.js/lib/languages/typescript'
import katex from 'katex'

for (const [name, language] of Object.entries({ bash, csharp, javascript, json, python, sql, typescript }))
  hljs.registerLanguage(name, language)

/** 在已渲染的正文中补充篇目、公式、代码高亮和阅读进度。 */
export function useReader(
  article: Ref<HTMLElement | undefined>,
  reader: Ref<HTMLElement | undefined>,
  editor: Ref<HTMLTextAreaElement | undefined>,
  active: Ref<ReaderDocument | undefined>,
) {
  const headings = ref<{ id: string; title: string; level: number }[]>([])
  const currentHeading = ref('')
  const progress = ref(0)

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

  function jump(id: string) {
    const heading = document.getElementById(id)
    if (heading && article.value?.contains(heading))
      heading.scrollIntoView({ block: 'start', behavior: 'instant' })
  }

  return { headings, currentHeading, progress, formatDocument, updateScroll, jump }
}
