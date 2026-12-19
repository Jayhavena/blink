import { clearDraft, readDraft, writeDraft } from './draftStorage'

interface Draft {
  text: string
  todo: boolean
  revision: number
}

// localStorage can return before Chromium flushes it to disk. Keep an independent
// per-account snapshot in IndexedDB, including a tombstone after submission.
let connection: Promise<IDBDatabase> | undefined
function database() {
  return connection ??= new Promise<IDBDatabase>((resolve, reject) => {
    const open = indexedDB.open('blink:drafts', 1)
    open.onupgradeneeded = () => open.result.createObjectStore('drafts')
    open.onerror = () => reject(open.error)
    open.onsuccess = () => {
      const db = open.result
      db.onclose = () => { connection = undefined }
      resolve(db)
    }
  }).catch(error => {
    connection = undefined
    throw error
  })
}

async function mirror(userId: string, draft?: Draft) {
  const db = await database()
  return new Promise<Draft | undefined>((resolve, reject) => {
    const tx = db.transaction('drafts', draft ? 'readwrite' : 'readonly', { durability: 'strict' })
    const store = tx.objectStore('drafts')
    const read = store.get(userId)
    read.onsuccess = () => {
      if (draft && (!read.result || draft.revision >= read.result.revision)) store.put(draft, userId)
    }
    tx.oncomplete = () => resolve(read.result)
    tx.onabort = () => reject(tx.error)
  })
}

const metaKey = (userId: string) => 'blink:draft-meta:' + userId

export function localDraft(userId: string): Draft {
  const text = readDraft(userId)
  try {
    const meta = JSON.parse(localStorage.getItem(metaKey(userId)) ?? 'null')
    if (Number.isSafeInteger(meta?.revision)) {
      return { text, todo: !!text && meta.todo === true, revision: meta.revision }
    }
  } catch { /* Legacy drafts only have the raw text field. */ }
  return { text, todo: false, revision: 0 }
}

function cache(userId: string, { text, todo, revision }: Draft) {
  if (!(text ? writeDraft(userId, text) : clearDraft(userId))) return false
  try {
    localStorage.setItem(metaKey(userId), JSON.stringify({ todo, revision }))
    return true
  } catch {
    return false
  }
}

export function persistDraft(userId: string, text: string, todo: boolean) {
  const revision = Math.max(Date.now(), localDraft(userId).revision + 1)
  const draft = { text, todo: !!text && todo, revision }
  const saved = cache(userId, draft)
  void mirror(userId, draft).catch(() => { /* localStorage remains available independently. */ })
  return saved
}

export async function recoverDraft(userId: string) {
  const copy = await mirror(userId).catch(() => undefined)
  if (copy && copy.revision > localDraft(userId).revision && typeof copy.text === 'string') {
    cache(userId, copy)
    return copy
  }
}
