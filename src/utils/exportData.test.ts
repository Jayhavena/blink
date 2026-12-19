import { afterEach, expect, it, vi } from 'vitest'
import type { Item } from '../sync/types'
import { downloadItems, exportName, formatItemsAsJson, formatItemsAsMarkdown } from './exportData'

const note: Item = {
  id: 'note', ownerId: 'user', content: '第一行\r\n第二行', isTodo: false, done: false,
  pinned: true, createdAt: 1, updatedAt: 2, doneAt: null, deletedAt: null,
}
const todo = { ...note, id: 'todo', content: '待处理', isTodo: true }
const done = { ...todo, id: 'done', content: '已处理', done: true, doneAt: 2 }
const deleted = { ...note, id: 'deleted', content: '不可见', deletedAt: 0 }
const items = [done, deleted, note, todo]

it('keeps every active field in input order and excludes even epoch-zero deletions', () => {
  const backup = JSON.parse(formatItemsAsJson(items))
  expect(backup).toMatchObject({ format: 'Blink', version: 1, items: [done, note, todo] })
  expect(Date.parse(backup.exportedAt)).toBeGreaterThan(0)
  expect(JSON.parse(formatItemsAsJson([deleted])).items).toEqual([])
})

it('uses the local calendar date for both downloads', () => {
  const now = new Date(2026, 0, 2, 0, 1)
  expect(exportName(true, now)).toBe('Blink-2026-01-02.json')
  expect(exportName(false, now)).toBe('Blink-2026-01-02.md')
})

it('groups active items and preserves multiline content in the same list item', () => {
  expect(formatItemsAsMarkdown(items)).toBe(`# Blink

## 未完成待办

- [ ] 待处理

## 灵感

- 第一行  \n  第二行

## 已完成待办

- [x] 已处理
`)
})

it('escapes inline markup from plain text and skips empty sections', () => {
  expect(formatItemsAsMarkdown([{ ...note, content: '<b>[x](url)' }]))
    .toBe('# Blink\n\n## 灵感\n\n- \\<b\\>\\[x\\](url)\n')
})

afterEach(() => {
  vi.restoreAllMocks()
  vi.unstubAllGlobals()
  vi.useRealTimers()
})

it('releases the temporary link and blob even if the download is blocked', () => {
  vi.useFakeTimers()
  const link = { click() { throw new Error('Blocked') }, remove: vi.fn() }
  vi.stubGlobal('document', { createElement: () => link, body: { append: vi.fn() } })
  vi.spyOn(URL, 'createObjectURL').mockReturnValue('blob:test')
  const revoke = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => {})

  expect(() => downloadItems(items, 'json')).toThrow('Blocked')
  expect(link.remove).toHaveBeenCalledOnce()
  vi.runAllTimers()
  expect(revoke).toHaveBeenCalledWith('blob:test')
})
