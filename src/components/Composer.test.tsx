import type { KeyboardEvent } from 'react'
import { renderToStaticMarkup } from 'react-dom/server'
import { describe, expect, it, vi } from 'vitest'
import { Composer, shouldSubmit } from './Composer'

const enter = { key: 'Enter', ctrlKey: false, metaKey: false, shiftKey: false, altKey: false, repeat: false, nativeEvent: { isComposing: false, keyCode: 13 } }

describe('composer shortcuts in compact and expanded layouts', () => {
  it.each([
    ['Ctrl+Enter', { ctrlKey: true }, true],
    ['Cmd+Enter', { metaKey: true }, true],
    ['newline', {}, false],
    ['selection', { ctrlKey: true, nativeEvent: { isComposing: true } }, false],
    ['legacy IME', { metaKey: true, nativeEvent: { keyCode: 229 } }, false],
    ['repeat', { ctrlKey: true, repeat: true }, false],
    ['modifier', { ctrlKey: true, shiftKey: true }, false],
    ['dismiss', { key: 'Escape' }, false],
  ] as const)('%s', (_, overrides, expected) => {
    expect(shouldSubmit({ ...enter, ...overrides } as KeyboardEvent<HTMLTextAreaElement>)).toBe(expected)
  })

  it('offers an explicit editor entry and descriptive close action without posting on mount', () => {
    const createItem = vi.fn()
    const html = renderToStaticMarkup(<Composer userId="test" createItem={createItem}
      asTodo={false} onRestoreMode={vi.fn()} onToggle={vi.fn()} onSaved={vi.fn()} />)
    expect(html).toContain('aria-haspopup="dialog"')
    expect(html).toContain('收起编辑器，保留草稿')
    expect(html).toContain('收起不会发送')
    expect(html).not.toMatch(/<dialog[^>]* open(?:=|\s|>)/)
    expect(createItem).not.toHaveBeenCalled()
  })
})
