import type { Item } from './types'

export type Patch = Partial<Omit<Item, 'id' | 'ownerId'>> & { updatedAt: number }
export interface Change {
  request: string
  ids: string[]
  patch: Patch
}

export interface Snapshot {
  rows: Item[]
  revision: number
  queue: Change[]
}

export type Row = Item & { revision: number }

// Remote rows are authoritative. Replay local intent over them until the server
// acknowledges it AND we have fetched the corresponding delta.
export function projectItems(state: Snapshot, ownerId: string) {
  const rows = new Map(state.rows.filter(row => row.ownerId === ownerId).map(row => [row.id, row]))
  for (const { ids, patch } of state.queue) {
    for (const id of ids) {
      const row = rows.get(id)
      if (patch.createdAt != null) {
        if (!row) rows.set(id, {
          id, ownerId, content: patch.content!, isTodo: patch.isTodo!, createdAt: patch.createdAt,
          updatedAt: patch.updatedAt, pinned: false, done: false, deletedAt: null, doneAt: null,
        })
      } else if (row) {
        if (row.deletedAt != null && patch.deletedAt !== null) continue
        if (!row.isTodo && patch.done != null && patch.isTodo == null) continue
        rows.set(id, { ...row, ...patch })
      }
    }
  }
  const items: Item[] = []
  const deletedItems: Item[] = []
  for (const item of rows.values()) {
    if (item.deletedAt == null) items.push(item)
    else deletedItems.push(item)
  }
  return { items, deletedItems }
}

export function reconcile(state: Snapshot, changes: Row[], acknowledged: Set<string>) {
  const rows = new Map(state.rows.map(row => [row.id, row]))
  for (const { revision, ...item } of changes) {
    // Another tab may already have advanced this cursor.
    if (revision <= state.revision) continue
    rows.set(item.id, item)
    state.revision = revision
  }
  state.rows = [...rows.values()]
  state.queue = state.queue.filter(change => !acknowledged.has(change.request))
}
