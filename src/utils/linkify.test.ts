import { describe, expect, it } from 'vitest'
import { linkify } from './linkify'

describe('linkify', () => {
  it('preserves prose, line breaks and all punctuation between URLs', () => {
    const text = '看（https://a.test/路径?q=1,2&b=x#top），还有 http://b.test,.\n结束。'
    expect(linkify(text)).toEqual([
      { type: 'text', value: '看（' },
      { type: 'url', value: 'https://a.test/路径?q=1,2&b=x#top' },
      { type: 'text', value: '），还有 ' },
      { type: 'url', value: 'http://b.test' },
      { type: 'text', value: ',.\n结束。' },
    ])
  })

  it('separates adjacent links and keeps balanced parentheses and IPv6 hosts', () => {
    const text = '(HTTPS://a.test/a_(b)).,http://[::1]:8080，https://c.test。中文'
    const segments = linkify(text)
    expect(segments.filter(s => s.type === 'url').map(s => s.value)).toEqual([
      'HTTPS://a.test/a_(b)', 'http://[::1]:8080', 'https://c.test',
    ])
    expect(segments.map(s => s.value).join('')).toBe(text)
  })

  it('accepts an ASCII label and strips only unmatched closing brackets', () => {
    const text = '链接:https://a.test,http://b.test。另见 [http://[::1]].'
    expect(linkify(text).filter(s => s.type === 'url').map(s => s.value)).toEqual([
      'https://a.test', 'http://b.test', 'http://[::1]',
    ])
  })

  it('recognizes a leading URL and a URL after Chinese text, skipping embedded schemes', () => {
    const text = 'https://a.test xhttps://b.test /http://c.test 见https://d.test'
    expect(linkify(text)).toEqual([
      { type: 'url', value: 'https://a.test' },
      { type: 'text', value: ' xhttps://b.test /http://c.test 见' },
      { type: 'url', value: 'https://d.test' },
    ])
  })

  it('keeps unsupported schemes, embedded protocols and invalid hosts as plain text', () => {
    const text = 'javascript:alert(1) data:text/html,<b> ftp://a.test xhttps://a.test https:///x http://a:bad'
    expect(linkify(text)).toEqual([{ type: 'text', value: text }])
    expect(linkify('')).toEqual([])
  })
})
