export interface LinkSegment {
  type: 'text' | 'url'
  value: string
}

// CJK punctuation separates prose even without spaces. Keep ASCII query delimiters.
const candidate = /https?:\/\/(?![/?#])(?:(?![,.;!?]https?:\/\/)[^\s<>"`\\。，、！？；：（）【】《》“”‘’])+/gi

function trimEnd(value: string): string {
  // Keep pairs in paths and IPv6 hosts, but strip surrounding prose delimiters.
  let parens = 0
  let brackets = 0
  for (const char of value) {
    if (char === '(') parens++
    if (char === ')') parens--
    if (char === '[') brackets++
    if (char === ']') brackets--
  }

  let end = value.length
  while (end > 0) {
    const char = value[end - 1]
    if (char === ')' && parens < 0) parens++
    else if (char === ']' && brackets < 0) brackets++
    else if (!".,;:!?…'".includes(char)) break
    end--
  }
  return value.slice(0, end)
}

export function linkify(text: string): LinkSegment[] {
  const segments: LinkSegment[] = []
  let cursor = 0
  for (const match of text.matchAll(candidate)) {
    // Safari before 16.4 cannot parse a regular expression with lookbehind.
    if (match.index > 0 && /[\w+/-]/.test(text[match.index - 1])) continue
    const value = trimEnd(match[0])
    try {
      new URL(value)
    } catch {
      continue
    }

    if (cursor < match.index) {
      segments.push({ type: 'text', value: text.slice(cursor, match.index) })
    }
    segments.push({ type: 'url', value })
    cursor = match.index + value.length
  }
  if (cursor < text.length) segments.push({ type: 'text', value: text.slice(cursor) })
  return segments
}
