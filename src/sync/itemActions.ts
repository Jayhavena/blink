import { id, type TransactionChunk } from '@instantdb/react'
import type { Client } from './instantClient'
import type schema from './schema'
import type { Item, SyncActions } from './types'

type Change = TransactionChunk<typeof schema, 'items'>
type Patch = Partial<Omit<Item, 'id' | 'ownerId' | 'createdAt' | 'updatedAt'>>

function trimmed(content: string) {
  if (!content.trim()) throw new Error('内容不能为空')
  return content.trim()
}

export function itemActions(
  db: Client,
  ownerId: string | null,
  owned: readonly Item[],
  pending: (delta: number) => void,
): SyncActions {
  // A timer or undo callback can outlive the session that created it.
  async function commit(changes: Change[]) {
    if (!changes.length) return
    const user = await db.getAuth()
    if (!ownerId || user?.id !== ownerId || user.isGuest) throw new Error('登录状态已变化')
    pending(1)
    try {
      await db.transact(changes)
    } finally {
      pending(-1)
    }
  }

  function active(itemId: string) {
    const item = owned.find(row => row.id === itemId && row.deletedAt == null)
    if (!item) throw new Error('条目不存在')
    return item
  }

  function update(item: Item, patch: Patch, updatedAt = Date.now()) {
    return db.tx.items[item.id].update({ ...patch, updatedAt }, { upsert: false })
  }

  return {
    async createItem(content, isTodo = false) {
      if (!ownerId) throw new Error('请先登录')
      const now = Date.now()
      await commit([db.tx.items[id()].create({
        ownerId, content: trimmed(content), isTodo, done: false, pinned: false,
        createdAt: now, updatedAt: now, doneAt: null, deletedAt: null,
      })])
    },
    async updateContent(itemId, content) {
      await commit([update(active(itemId), { content: trimmed(content) })])
    },
    async toggleTodo(itemId) {
      const item = active(itemId)
      await commit([update(item, { isTodo: !item.isTodo, done: false, doneAt: null })])
    },
    async toggleDone(itemId) {
      const item = active(itemId)
      if (!item.isTodo) throw new Error('只能勾选待办')
      const now = Date.now()
      await commit([update(item, { done: !item.done, doneAt: item.done ? null : now }, now)])
    },
    async togglePinned(itemId) {
      const item = active(itemId)
      await commit([update(item, { pinned: !item.pinned })])
    },
    async softDelete(itemId) {
      const now = Date.now()
      await commit([update(active(itemId), { deletedAt: now }, now)])
    },
    async clearCompleted() {
      const completed = owned.filter(item => item.deletedAt == null && item.isTodo && item.done)
      const now = Date.now()
      await commit(completed.map(item => update(item, { deletedAt: now }, now)))
      return completed.map(item => item.id)
    },
    async restoreItems(ids) {
      // Undo may use the snapshot from just before the delete transaction.
      const selected = new Set(ids)
      const items = owned.filter(item => selected.has(item.id))
      if (items.length !== selected.size) throw new Error('条目不存在')
      const now = Date.now()
      await commit(items.map(item => update(item, { deletedAt: null }, now)))
    },
  }
}
