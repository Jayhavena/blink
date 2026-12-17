import { createElement } from 'react'
import { renderToStaticMarkup } from 'react-dom/server'
import { beforeEach, expect, it, vi } from 'vitest'
import { createSyncAdapter } from './syncAdapter'
import type { Item, SyncAdapter } from './types'

const client = vi.hoisted(() => ({
  useAuth: vi.fn(),
  getAuth: vi.fn(),
  useQuery: vi.fn(),
  useConnectionStatus: vi.fn(),
  transact: vi.fn(),
  auth: { sendMagicCode: vi.fn(), signInWithMagicCode: vi.fn(), signOut: vi.fn() },
}))

vi.mock('./instantClient', async () => {
  const { tx } = await import('@instantdb/react')
  return { createClient: () => ({ ...client, tx }) }
})

const adapter = createSyncAdapter('test')
const note: Item = {
  id: 'note', ownerId: 'a', content: '灵感', isTodo: false, done: false, pinned: false,
  createdAt: 1, updatedAt: 1, deletedAt: null, doneAt: null,
}
const todo = { ...note, id: 'todo', isTodo: true }
const done = { ...todo, id: 'done', done: true, doneAt: 2 }
const deleted = { ...done, id: 'deleted', deletedAt: 0 }
const other = { ...done, id: 'other', ownerId: 'b' }

function snapshot() {
  let state: ReturnType<SyncAdapter['useItems']>
  function Probe() {
    state = adapter.useItems()
    return null
  }
  renderToStaticMarkup(createElement(Probe))
  return state!
}

beforeEach(() => {
  vi.resetAllMocks()
  client.useAuth.mockReturnValue({ user: { id: 'a' } })
  client.getAuth.mockResolvedValue({ id: 'a' })
  client.useConnectionStatus.mockReturnValue('authenticated')
  client.useQuery.mockReturnValue({ data: { items: [note, todo, done, deleted, other] } })
})

it('skips subscriptions and rejects writes without an authenticated account', async () => {
  for (const state of [{ isLoading: true }, { user: null }, { user: { isGuest: true, id: 'a' } }, { error: {} }]) {
    client.useAuth.mockReturnValue(state)
    const { items, actions } = snapshot()
    expect(client.useQuery).toHaveBeenLastCalledWith(null)
    expect(items).toEqual([])
    await expect(actions.createItem('x')).rejects.toThrow()
  }
  expect(client.transact).not.toHaveBeenCalled()
})

it('scopes queries, hides stale and deleted rows and rejects callbacks after switching accounts', async () => {
  const { items, actions, status } = snapshot()
  expect(client.useQuery).toHaveBeenCalledWith({ items: { $: { where: { ownerId: 'a' } } } })
  expect(items).toEqual([note, todo, done])
  expect(status).toBe('synced')
  await expect(actions.togglePinned('other')).rejects.toThrow()
  await expect(actions.restoreItems(['deleted', 'other'])).rejects.toThrow()
  client.getAuth.mockResolvedValue({ id: 'b' })
  await expect(actions.softDelete('note')).rejects.toThrow()
  await expect(actions.restoreItems(['deleted'])).rejects.toThrow()
  expect(client.transact).not.toHaveBeenCalled()
})

it('reports an offline cold start even before the SDK registers a disconnect', () => {
  vi.stubGlobal('navigator', { onLine: false })
  try {
    client.useConnectionStatus.mockReturnValue('connecting')
    expect(snapshot()).toMatchObject({ items: [note, todo, done], status: 'offline' })
    client.useConnectionStatus.mockReturnValue('authenticated')
    expect(snapshot().status).toBe('offline')
  } finally {
    vi.unstubAllGlobals()
  }
})

it('uses the local cache offline and normalizes missing timestamps', () => {
  client.useConnectionStatus.mockReturnValue('closed')
  client.useQuery.mockReturnValue({ data: { items: [{ ...note, doneAt: undefined, deletedAt: undefined }] } })
  expect(snapshot()).toMatchObject({ items: [note], status: 'offline' })
  client.useConnectionStatus.mockReturnValue('connecting')
  expect(snapshot().status).toBe('syncing')
  client.useQuery.mockReturnValue({ error: {} })
  expect(snapshot()).toMatchObject({ items: [], status: 'offline' })
})

it('sends trimmed content and server-independent creation defaults, propagating failed writes', async () => {
  const { actions } = snapshot()
  await expect(actions.createItem(' \n')).rejects.toThrow()
  await expect(actions.updateContent('note', '  ')).rejects.toThrow()
  await expect(actions.toggleDone('note')).rejects.toThrow()
  expect(client.transact).not.toHaveBeenCalled()
  await actions.createItem('  新待办  ', true)
  const [op, entity, itemId, fields] = client.transact.mock.calls[0][0][0].__ops[0]
  expect([op, entity, itemId]).toEqual(['create', 'items', expect.stringMatching(/^[a-f0-9-]{36}$/)])
  expect(fields).toEqual({
    ownerId: 'a', content: '新待办', isTodo: true, pinned: false, done: false,
    doneAt: null, deletedAt: null, createdAt: expect.any(Number), updatedAt: fields.createdAt,
  })
  client.transact.mockRejectedValueOnce(new Error('denied'))
  await expect(actions.updateContent('note', '  更新 ')).rejects.toThrow('denied')
  expect(client.transact.mock.calls[1][0][0].__ops[0][3].content).toBe('更新')
})

it('keeps completion fields together and never upserts a missing item', async () => {
  const { actions } = snapshot()
  await actions.toggleDone('todo')
  await actions.toggleDone('done')
  await actions.toggleTodo('done')
  await actions.togglePinned('note')
  await actions.softDelete('note')
  const patches = client.transact.mock.calls.map(([batch]) => {
    const [op, , , fields, opts] = batch[0].__ops[0]
    expect([op, opts]).toEqual(['update', { upsert: false }])
    return fields
  })
  expect(patches).toMatchObject([
    { done: true, doneAt: patches[0].updatedAt },
    { done: false, doneAt: null },
    { isTodo: false, done: false, doneAt: null },
    { pinned: true },
    { deletedAt: patches[4].updatedAt },
  ])
})

it('clears only active completed todos in one transaction and undoes exactly those IDs', async () => {
  client.useQuery.mockReturnValue({ data: { items: [todo, done, { ...done, id: 'second' }, deleted, other] } })
  const { actions } = snapshot()
  const ids = await actions.clearCompleted()
  expect(ids).toEqual(['done', 'second'])
  await actions.restoreItems(ids)
  expect(client.transact).toHaveBeenCalledTimes(2)
  for (const [index, [batch]] of client.transact.mock.calls.entries()) {
    expect(batch.map((chunk: { __ops: unknown[][] }) => chunk.__ops[0][2])).toEqual(ids)
    const timestamp = batch[0].__ops[0][3].updatedAt
    for (const change of batch) {
      expect(change.__ops[0][3]).toEqual({ updatedAt: timestamp, deletedAt: index ? null : timestamp })
    }
  }
})

it('preserves leading zeroes in six-digit email codes and never submits invalid codes', async () => {
  const email = 'user@example.invalid'
  await adapter.sendMagicCode(` ${email} `)
  expect(client.auth.sendMagicCode).toHaveBeenCalledWith({ email })
  await expect(adapter.verifyMagicCode(email, '12345a')).rejects.toThrow()
  expect(client.auth.signInWithMagicCode).not.toHaveBeenCalled()
  await adapter.verifyMagicCode(email, '012345')
  expect(client.auth.signInWithMagicCode).toHaveBeenCalledWith({ email, code: '012345' })
  await adapter.signOut()
  expect(client.auth.signOut).toHaveBeenCalledOnce()
})
