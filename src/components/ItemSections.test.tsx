import { renderToStaticMarkup } from 'react-dom/server'
import { expect, it, vi } from 'vitest'
import type { Item } from '../sync/types'
import { ItemText, searchPattern } from './ItemText'
import { groupItems, ItemSections } from './ItemSections'

const base: Item = {
  id: 'note', ownerId: 'user', content: 'Blink 笔记', isTodo: false, done: false, pinned: false,
  createdAt: 10, updatedAt: 10, doneAt: null, deletedAt: null,
}
const todo = { ...base, id: 'todo', isTodo: true }
const done = { ...todo, id: 'done', done: true, doneAt: 20 }

it('sorts pins independently, using completion time with an update fallback for completed items', () => {
  const pinned = { ...base, id: 'first', pinned: true, createdAt: 1 }
  const pinnedTodo = { ...todo, id: 'second', pinned: true, createdAt: 2 }
  const recent = { ...todo, id: 'recent', createdAt: 15 }
  const fallback = { ...done, id: 'fallback', doneAt: null, updatedAt: 30 }
  const earlier = { ...done, id: 'earlier', pinned: true, doneAt: 15, updatedAt: 40 }
  const items = Object.freeze([todo, base, earlier, recent, done, pinned, fallback, pinnedTodo])
  expect(groupItems(items, 'all', '')).toEqual({
    todos: [pinnedTodo, recent, todo], notes: [pinned, base], completed: [fallback, done, earlier],
  })
})

it('applies search and tabs together and excludes epoch-zero soft deletions', () => {
  const items = [todo, done, base, { ...todo, content: '其他' }, { ...base, deletedAt: 0 }]
  expect(groupItems(items, 'todo', ' BLINK ')).toEqual({ todos: [todo], completed: [done], notes: [] })
  expect(groupItems(items, 'note', '笔记')).toEqual({ todos: [], completed: [], notes: [base] })
})

it('escapes user text, links HTTP safely and keeps completed content collapsed initially', () => {
  const html = renderToStaticMarkup(
    <ItemSections items={[{ ...base, content: '<b> https://example.com。javascript:alert(1)' }, done]}
      cacheStatus="ready" status="synced" filter="all" query="" onDeleted={vi.fn()} onNotify={vi.fn()}
      actions={{
        importBackup: vi.fn(), createItem: vi.fn(), updateContent: vi.fn(), toggleTodo: vi.fn(), toggleDone: vi.fn(),
        togglePinned: vi.fn(), softDelete: vi.fn(), clearCompleted: vi.fn(), restoreItems: vi.fn(),
      }} />,
  )
  expect(html).toContain('&lt;b&gt;')
  expect(html).toContain('href="https://example.com" target="_blank" rel="noopener noreferrer"')
  expect(html).not.toContain('href="javascript:')
  expect(html).toContain('已完成 (1)')
  expect(html).not.toContain('Blink 笔记')
})

it('highlights every literal match without interpreting regex or HTML syntax', () => {
  const content = '<img> [A.]* and [a.]*'
  const query = ' [a.]* '
  const items = [{ ...base, content }, todo]
  expect(groupItems(items, 'all', query).notes).toEqual([items[0]])
  const html = renderToStaticMarkup(<ItemText content={content} pattern={searchPattern(query)} />)
  expect(html).toBe('&lt;img&gt; <mark>[A.]*</mark> and <mark>[a.]*</mark>')
  expect(searchPattern('   ')).toBeNull()
})

it('highlights a phrase crossing a link boundary without changing its href', () => {
  const content = '见 https://example.com/page。'
  const html = renderToStaticMarkup(<ItemText content={content} pattern={searchPattern('见 HTTPS://EX')} />)
  expect(html).toContain('<mark>见 </mark><a href="https://example.com/page"')
  expect(html).toContain('<mark>https://ex</mark>ample.com/page</a>。')
})
