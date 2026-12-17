import { afterEach, expect, it, vi } from 'vitest'
import { clearDraft, readDraft, writeDraft } from './draftStorage'

afterEach(() => vi.unstubAllGlobals())

it('preserves unsent whitespace and clears only the submitting account', () => {
  const data = new Map<string, string>()
  const storage = {
    getItem: (key: string) => data.get(key) ?? null,
    setItem: (key: string, value: string) => data.set(key, value),
    removeItem: (key: string) => data.delete(key),
  }
  writeDraft('a', '旧内容', storage)
  writeDraft('a', '  未完成\n', storage)
  expect(readDraft('a', storage)).toBe('  未完成\n')
  expect(readDraft('b', storage)).toBe('')
  writeDraft('b', '保留', storage)
  clearDraft('a', storage)
  expect(readDraft('a', storage)).toBe('')
  expect(readDraft('b', storage)).toBe('保留')
})

it('survives a blocked localStorage getter', () => {
  vi.stubGlobal('window', {
    get localStorage() { throw new DOMException('Blocked', 'SecurityError') },
  })
  expect(readDraft('a')).toBe('')
  expect(writeDraft('a', '内容')).toBe(false)
  expect(clearDraft('a')).toBe(false)
})

it('returns safe fallbacks when individual operations fail', () => {
  const denied = () => { throw new DOMException('Blocked', 'SecurityError') }
  const storage = {
    getItem: denied,
    setItem() { throw new DOMException('Full', 'QuotaExceededError') },
    removeItem: denied,
  }
  expect(readDraft('a', storage)).toBe('')
  expect(writeDraft('a', '内容', storage)).toBe(false)
  expect(clearDraft('a', storage)).toBe(false)
})
