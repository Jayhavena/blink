import { renderToStaticMarkup } from 'react-dom/server'
import { expect, it, vi } from 'vitest'
import { ShareDialog, sharedText } from './ShareDialog'

it('accepts native plain text only, ignoring blank, unmarked and window messages', () => {
  const data = 'blink-share:  灵感\nhttps://example.org/?a=1&b=2  '
  expect(sharedText({ source: null, data })).toBe('  灵感\nhttps://example.org/?a=1&b=2  ')
  expect(sharedText({ source: {} as Window, data })).toBeNull()
  for (const value of [null, {}, 'url', 'blink-share:  \n']) {
    expect(sharedText({ source: null, data: value })).toBeNull()
  }
})

it('prefills literal text without saving, interpreting markup or opening links', () => {
  const createItem = vi.fn()
  const share = { text: '</textarea><script>1</script> https://example.org/', dismiss: vi.fn() }
  const html = renderToStaticMarkup(<ShareDialog share={share} createItem={createItem} onSaved={vi.fn()} />)
  expect(html).toContain('&lt;script&gt;1&lt;/script&gt; https://example.org/')
  expect(html).not.toMatch(/<script|href=/)
  expect(html).toContain('确认保存')
  expect(html).toContain('取消')
  expect(createItem).not.toHaveBeenCalled()
})
