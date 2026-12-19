import { expect, it } from 'vitest'
import { itemActions } from './itemActions'
import { reconcile, visibleItems, type Snapshot } from './outbox'
import type { Item } from './types'

const note: Item = {
  id: 'note', ownerId: 'a', content: '灵感', isTodo: false, done: false, pinned: false,
  createdAt: 1, updatedAt: 1, deletedAt: null, doneAt: null,
}
const done = { ...note, id: 'done', isTodo: true, done: true, doneAt: 2 }

function local(rows: Item[] = []) {
  const state: Snapshot = { rows, revision: 0, queue: [] }
  const items = () => visibleItems(state, 'a')
  const actions = itemActions(async plan => {
    const change = plan(items())
    if (change) state.queue.push(change)
  })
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
  expect(visibleItems(structuredClone(state), 'a')[0]).toMatchObject({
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
  const actions = itemActions(async () => { throw new Error('quota') })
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
