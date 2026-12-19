import { afterEach, expect, it, vi } from 'vitest'
import { localDraft, persistDraft, recoverDraft } from './draftRecovery'

afterEach(() => {
  vi.unstubAllGlobals()
  vi.useRealTimers()
})

it('retains legacy text and scopes draft types and clears to one account without IndexedDB', async () => {
  const data = new Map([['blink:draft:a', '  旧草稿\n']])
  const localStorage = {
    setItem: (key: string, value: string) => data.set(key, value),
    getItem: (key: string) => data.get(key) ?? null,
    removeItem: (key: string) => data.delete(key),
  }
  vi.stubGlobal('localStorage', localStorage)
  vi.stubGlobal('window', { localStorage })
  vi.useFakeTimers()
  vi.setSystemTime(1000)
  expect(localDraft('a')).toEqual({ text: '  旧草稿\n', todo: false, revision: 0 })
  expect(persistDraft('a', '待办', true)).toBe(true)
  persistDraft('b', '另外一条', false)
  expect(localDraft('a')).toEqual({ text: '待办', todo: true, revision: 1000 })
  persistDraft('a', '', true)
  await expect(recoverDraft('a')).resolves.toBeUndefined()
  expect(localDraft('a')).toEqual({ text: '', todo: false, revision: 1001 })
  expect(localDraft('b')).toMatchObject({ text: '另外一条', todo: false })
})

it('reports blocked persistence without crashing or fabricating a recovered draft', async () => {
  expect(persistDraft('user', '未保存', true)).toBe(false)
  expect(localDraft('user').text).toBe('')
  await expect(recoverDraft('user')).resolves.toBeUndefined()
})
