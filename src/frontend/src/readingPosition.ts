// Map a point near the top of the viewport to a fractional Markdown line.
function interpolate(x: number, a: number, b: number, from: number, to: number) {
  return b <= a ? from : from + Math.max(0, Math.min(1, (x - a) / (b - a))) * (to - from)
}

export function mapPosition(view: HTMLElement, content: HTMLElement, text: string, line?: number) {
  const offset = 32
  const y = view.scrollTop + offset
  const lines = text.split('\n')
  if (content instanceof HTMLTextAreaElement) {
    // Mirror the editor's wrapping, including long lines and Chinese text.
    const mirror = document.createElement('div')
    mirror.className = 'document source-document'
    mirror.style.cssText = content.style.cssText
    Object.assign(mirror.style, {
      position: 'absolute', visibility: 'hidden', width: content.clientWidth + 'px',
      top: '0', left: '0', pointerEvents: 'none', overflowWrap: 'break-word',
    })
    const node = document.createTextNode(text + ' ')
    mirror.append(node)
    content.after(mirror)
    try {
      const starts = [0]
      for (const value of lines) starts.push(starts[starts.length - 1] + value.length + 1)
      const range = document.createRange()
      const top = mirror.getBoundingClientRect().top
      const height = parseFloat(getComputedStyle(content).lineHeight)
      function row(i: number) {
        if (i >= lines.length) return mirror.offsetHeight - 80
        range.setStart(node, starts[i])
        range.setEnd(node, starts[i] + 1)
        const rect = range.getBoundingClientRect()
        return rect.top - top - (height - rect.height) / 2
      }
      if (line !== undefined) {
        const i = Math.floor(line)
        return interpolate(line, i, i + 1, row(i), row(i + 1)) - offset
      }
      let lo = 0, hi = lines.length
      while (hi - lo > 1) {
        const mid = Math.floor((lo + hi) / 2)
        if (row(mid) <= y) lo = mid
        else hi = mid
      }
      return interpolate(y, row(lo), row(hi), lo, hi)
    } finally {
      mirror.remove()
    }
  }

  const origin = view.getBoundingClientRect().top - view.scrollTop
  let lastLine = 0, lastY = offset
  const blocks = content.querySelectorAll<HTMLElement>('[data-line]')
  for (const block of blocks) {
    const nextLine = Number(block.dataset.line)
    const nextY = block.getBoundingClientRect().top - origin
    if (line === undefined ? nextY > y : nextLine > line)
      return line === undefined ? interpolate(y, lastY, nextY, lastLine, nextLine)
        : interpolate(line, lastLine, nextLine, lastY, nextY) - offset
    lastLine = nextLine
    lastY = nextY
  }
  const end = content.getBoundingClientRect().bottom - origin - 80
  return line === undefined ? interpolate(y, lastY, end, lastLine, lines.length)
    : interpolate(line, lastLine, lines.length, lastY, end) - offset
}
