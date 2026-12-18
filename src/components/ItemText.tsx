import type { ReactNode } from 'react'
import { linkify } from '../utils/linkify'

export function searchPattern(query: string) {
  const text = query.trim()
  return text ? new RegExp(text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&'), 'iu') : null
}

// Match the whole string first so a phrase can span plain text and a link.
// Slice only the displayed text, leaving the destination intact.
export function ItemText({ content, pattern }: { content: string; pattern: RegExp | null }) {
  const hits = pattern ? content.matchAll(new RegExp(pattern, 'giu')) : null
  let hit = hits?.next().value
  let offset = 0
  return linkify(content).map((segment, index) => {
    const end = offset + segment.value.length
    const parts: ReactNode[] = []
    while (hit && hit.index < end) {
      const start = Math.max(offset, hit.index)
      const stop = hit.index + hit[0].length
      if (start > offset) parts.push(content.slice(offset, start))
      parts.push(<mark key={start}>{content.slice(start, Math.min(stop, end))}</mark>)
      offset = Math.min(stop, end)
      if (stop > end) break
      hit = hits?.next().value
    }
    if (offset < end) parts.push(content.slice(offset, end))
    offset = end
    return segment.type === 'url'
      ? <a key={index} href={segment.value} target="_blank" rel="noopener noreferrer"
          className="underline decoration-neutral-400 underline-offset-4"
          onClick={event => event.stopPropagation()}>{parts}</a>
      : parts
  })
}
