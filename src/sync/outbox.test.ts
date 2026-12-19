import { expect, it } from 'vitest'
import { itemActions } from './itemActions'
import { reconcile, projectItems, type Snapshot } from './outbox'
import type { Item } from './types'

const note: Item = {
  id: 'note', ownerId: 'a', content: '灵感', isTodo: false, done: false, pinned: false,
  createdAt: 1, updatedAt: 1, deletedAt: null, doneAt: null,
}
const done = { ...note, id: 'done', isTodo: true, done: true, doneAt: 2 }

function local(rows: Item[] = []) {
  const state: Snapshot = { rows, revision: 0, queue: [] }
  const items = () => projectItems(state, 'a').items
  const actions = itemActions(async plan => {
    const view = projectItems(state, 'a')
    const change = plan(view.items, view.deletedItems)
    if (Array.isArray(change)) state.queue.push(...change)
    else if (change) state.queue.push(change)
  }, 'a')
  return { state, items, actions }
}

it('restores offline creations, edits and completion from the persisted queue', async () => {
  const { actions, state, items } = local()
  await expect(actions.createItem('  ')).rejects.toThrow()
  const id = await actions.createItem('  待办  ', true)
  const [item] = items()
  expect(id).toBe(item.id)
  expect(item).toMatchObject({ content: '待办', done: false, isTodo: true, pinned: false })
  await actions.updateContent(item.id, ' 编辑 ')
  await actions.toggleDone(item.id)
  expect(projectItems(structuredClone(state), 'a').items[0]).toMatchObject({
    content: '编辑', done: true, doneAt: items()[0].updatedAt,
  })
  await actions.toggleTodo(item.id)
  expect(items()[0]).toMatchObject({ isTodo: false, done: false, doneAt: null })
  await expect(actions.toggleDone(item.id)).rejects.toThrow()
  expect(state.queue).toHaveLength(4)
})

it('scopes bulk delete and undo to visible completed rows of one account', async () => {
  const { actions, items, state } = local([
    done, note, { ...done, id: 'other', ownerId: 'b' }, { ...done, id: 'deleted', deletedAt: 0 },
  ])
  await expect(actions.togglePinned('other')).rejects.toThrow()
  const ids = await actions.clearCompleted()
  expect(ids).toEqual(['done'])
  expect(items()).toEqual([note])
  await actions.clearCompleted()
  expect(state.queue).toHaveLength(1)
  await actions.restoreItems(ids)
  expect(items().map(row => row.id)).toEqual(['done', 'note'])
})

it('merges new server fields and preserves edits enqueued during a request', async () => {
  const { state, items, actions } = local([note])
  await actions.togglePinned('note')
  const ack = new Set([state.queue[0].request])
  await actions.updateContent('note', 'pending')
  reconcile(state, [{ ...note, revision: 4, pinned: true }], ack)
  reconcile(state, [{ ...note, revision: 3 }], ack)
  expect(state.queue).toHaveLength(1)
  expect(items()[0]).toMatchObject({ pinned: true, content: 'pending' })
  expect(state.revision).toBe(4)
})

it('does not resurrect remote deletes or complete a remotely converted note', async () => {
  const { state, items, actions } = local([done, note])
  await actions.toggleDone('done')
  await actions.updateContent('note', 'stale')
  reconcile(state, [
    { ...note, id: 'done', revision: 1 },
    { ...note, deletedAt: 3, revision: 2 },
  ], new Set())
  expect(items()).toEqual([{ ...note, id: 'done' }])
  await expect(actions.softDelete('note')).rejects.toThrow()
})

it('rejects the submit when durable storage fails', async () => {
  const actions = itemActions(async () => { throw new Error('quota') }, 'a')
  await expect(actions.createItem('保留草稿')).rejects.toThrow('quota')
})

it('keeps invalid text out of the queue without rejecting valid emoji', async () => {
  const { actions, state, items } = local()
  await expect(actions.createItem('x\0')).rejects.toThrow()
  await expect(actions.createItem('\ud800')).rejects.toThrow()
  await actions.createItem('💡')
  expect(state.queue).toHaveLength(1)
  expect(items()[0].content).toBe('💡')
})

it('restores old backups as new records and rechecks queued copies on repeat', async () => {
  const { actions, items, state } = local([{ ...note, deletedAt: 3 }])
  const backup = JSON.stringify([note, { ...done, pinned: true }, note, { ...note, id: 'gone', deletedAt: 0 }])
  expect(await actions.importBackup(backup)).toBe(2)
  expect(items()).toEqual([
    { ...note, id: expect.any(String) }, { ...done, pinned: true, id: expect.any(String) },
  ])
  expect(items()[0].id).not.toBe(note.id)
  expect(state.queue).toHaveLength(4)
  expect(await actions.importBackup(backup)).toBe(0)
  expect(state.queue).toHaveLength(4)
})

it('never overwrites existing text or drops repeated tasks created later', async () => {
  const { actions, items } = local([note])
  const backup = [{ ...note, content: '旧版' }, { ...note, id: 'later', createdAt: 9 }]
  expect(await actions.importBackup(JSON.stringify(backup))).toBe(1)
  expect(items().map(row => row.content)).toEqual(['灵感', '灵感'])
})

it('fails the entire import before writing any mixed-owner or invalid backup', async () => {
  const { state, actions } = local()
  for (const invalid of [
    { ownerId: 'b' }, { done: true }, { doneAt: 0 }, { updatedAt: 1e22 }, { pinned: 1 },
    { content: '\ud800' }, { content: '  ' }, { content: 'abc\0' }, { id: null },
  ]) {
    await expect(actions.importBackup(JSON.stringify([note, { ...note, ...invalid }]))).rejects.toThrow()
  }
  for (const text of ['not json', '{}', '{"format":"Blink","version":2,"items":[]}']) {
    await expect(actions.importBackup(text)).rejects.toThrow()
  }
  expect(state.queue).toHaveLength(0)
})

it('keeps tombstones private and restores only currently deleted records, even offline', async () => {
  const archived = { ...done, pinned: true, deletedAt: 0 }
  const { state, actions } = local([note, archived, { ...archived, ownerId: 'b', id: 'other' }])
  const view = () => projectItems(structuredClone(state), 'a')
  expect(view()).toEqual({ items: [note], deletedItems: [archived] })
  await actions.restoreItems(['other', 'note', 'done', 'done'])
  expect(state.queue[0].ids).toEqual(['done'])
  expect(view().deletedItems).toEqual([])
  expect(view().items[1]).toMatchObject({ ...archived, updatedAt: expect.any(Number), deletedAt: null })
  await actions.restoreItems(['done'])
  expect(state.queue).toHaveLength(1)
  await actions.softDelete('note')
  expect(view().deletedItems.map(item => item.id)).toEqual(['note'])
  await actions.restoreItems(['note'])
  expect(view().items.map(row => row.id)).toEqual(['note', 'done'])
})

it('moves a remote batch into recently deleted and back by revision without duplicates', () => {
  const { state } = local([note, done])
  reconcile(state, [{ ...note, deletedAt: 20, revision: 2 }, { ...done, deletedAt: 20, revision: 3 }], new Set())
  expect(projectItems(state, 'a').deletedItems).toHaveLength(2)
  reconcile(state, [{ ...done, revision: 4 }, { ...done, revision: 4 }], new Set())
  expect(projectItems(state, 'a')).toEqual({ items: [done], deletedItems: [{ ...note, deletedAt: 20 }] })
})
