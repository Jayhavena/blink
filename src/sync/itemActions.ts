import { missingItems, parseBackup } from './backup'
import type { Item, SyncActions } from './types'
import type { Change, Patch } from './outbox'

export type Enqueue = (plan: (items: Item[], deletedItems: Item[]) => Change | Change[] | null) => Promise<void>

function trimmed(content: string) {
  if (!content.trim()) throw new Error('内容不能为空')
  // PostgreSQL text rejects NUL and unpaired UTF-16 surrogates. Reject before
  // clearing the draft so a malformed paste cannot stall the entire queue.
  if (content.includes('\0') || /[\uD800-\uDFFF]/u.test(content)) throw new Error('内容含无效字符')
  return content.trim()
}

function change(ids: string[], patch: Patch): Change | null {
  return ids.length ? { request: crypto.randomUUID(), ids, patch } : null
}

export function itemActions(enqueue: Enqueue, owner: string): SyncActions {
  function update(id: string, build: (item: Item, now: number) => Partial<Patch>) {
    return enqueue(items => {
      const item = items.find(row => row.id === id)
      if (!item) throw new Error('条目不存在')
      const now = Date.now()
      return change([id], { ...build(item, now), updatedAt: now })
    })
  }

  return {
    async createItem(content, isTodo = false) {
      const id = crypto.randomUUID()
      await enqueue(() => {
        const now = Date.now()
        return change([id], {
          content: trimmed(content), isTodo, createdAt: now, updatedAt: now,
        })
      })
      return id
    },
    async importBackup(text) {
      const rows = parseBackup(text, owner)
      let count = 0
      await enqueue(items => {
        // Recheck duplicates inside the same IndexedDB transaction as the queue write.
        const changes: Change[] = []
        for (const { content, isTodo, createdAt, updatedAt, pinned, done, doneAt } of missingItems(rows, items)) {
          const ids = [crypto.randomUUID()]
          changes.push({ request: crypto.randomUUID(), ids, patch: { content, isTodo, createdAt, updatedAt } })
          // The existing insert RPC initializes default flags. Restore the rest as field patches.
          if (pinned) changes.push({ request: crypto.randomUUID(), ids, patch: { pinned, updatedAt } })
          if (done) changes.push({ request: crypto.randomUUID(), ids, patch: { done, doneAt, updatedAt } })
          count++
        }
        return changes
      })
      return count
    },
    updateContent: (id, content) => update(id, () => ({ content: trimmed(content) })),
    toggleTodo: id => update(id, item => ({ isTodo: !item.isTodo, done: false, doneAt: null })),
    toggleDone: id => update(id, (item, now) => {
      if (!item.isTodo) throw new Error('只能勾选待办')
      return { done: !item.done, doneAt: item.done ? null : now }
    }),
    togglePinned: id => update(id, item => ({ pinned: !item.pinned })),
    softDelete: id => update(id, (_, now) => ({ deletedAt: now })),
    async clearCompleted() {
      let ids: string[] = []
      await enqueue(items => {
        ids = items.filter(item => item.isTodo && item.done).map(item => item.id)
        const now = Date.now()
        return change(ids, { deletedAt: now, updatedAt: now })
      })
      return ids
    },
    restoreItems: ids => enqueue((_, deletedItems) => {
      const requested = new Set(ids)
      const found = deletedItems.filter(row => requested.has(row.id)).map(row => row.id)
      return change(found, { deletedAt: null, updatedAt: Date.now() })
    }),
  }
}
