import type { Item } from '../sync/types'

const activeItems = (items: readonly Item[]) => items.filter(item => item.deletedAt == null)

export function formatItemsAsJson(items: readonly Item[]): string {
  return JSON.stringify({
    format: 'Blink', version: 1, exportedAt: new Date().toISOString(), items: activeItems(items),
  }, null, 2)
}

export function formatItemsAsMarkdown(items: readonly Item[]): string {
  const sections: Record<string, string[]> = { 未完成待办: [], 灵感: [], 已完成待办: [] }
  for (const item of activeItems(items)) {
    // Keep plain text literal and every continuation line inside its list item.
    const content = item.content
      .replace(/[\\`*_[\]<>#|~]/g, '\\$&')
      .replace(/\r\n?|\n/g, '  \n  ')
    if (!item.isTodo) sections.灵感.push(`- ${content}`)
    else if (item.done) sections.已完成待办.push(`- [x] ${content}`)
    else sections.未完成待办.push(`- [ ] ${content}`)
  }

  const blocks = ['# Blink']
  for (const [title, lines] of Object.entries(sections)) {
    if (lines.length) blocks.push(`## ${title}\n\n${lines.join('\n')}`)
  }
  return blocks.join('\n\n') + '\n'
}

export function exportName(json: boolean, now = new Date()) {
  const pad = (n: number) => String(n).padStart(2, '0')
  return `Blink-${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}.${json ? 'json' : 'md'}`
}

export function downloadItems(items: readonly Item[], format: 'markdown' | 'json'): void {
  const json = format === 'json'
  const content = json ? formatItemsAsJson(items) : formatItemsAsMarkdown(items)
  const type = json ? 'application/json' : 'text/markdown'
  const link = document.createElement('a')
  const url = URL.createObjectURL(new Blob([content], { type: `${type};charset=utf-8` }))
  try {
    link.href = url
    link.download = exportName(json)
    document.body.append(link)
    link.click()
  } finally {
    link.remove()
    // Give the browser time to start the download before releasing the blob.
    setTimeout(() => URL.revokeObjectURL(url), 1000)
  }
}
