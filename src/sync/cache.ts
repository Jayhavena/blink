import type { Snapshot } from './outbox'

// One atomic account snapshot is sufficient for a personal text list. Read the
// latest version inside each transaction so two tabs cannot overwrite a queue.
export function openCache(project: string, owner: string) {
  let connection: Promise<IDBDatabase> | undefined
  function open() {
    return new Promise<IDBDatabase>((resolve, reject) => {
      const request = indexedDB.open('blink:' + project, 1)
      request.onupgradeneeded = () => request.result.createObjectStore('accounts')
      request.onsuccess = () => {
        const db = request.result
        db.onclose = () => { connection = undefined }
        db.onversionchange = () => {
          db.close()
          connection = undefined
        }
        resolve(db)
      }
      request.onerror = () => reject(request.error)
    })
  }

  async function access(edit?: (state: Snapshot) => void) {
    const db = await (connection ??= open().catch(error => {
      connection = undefined
      throw error
    }))
    return new Promise<Snapshot>((resolve, reject) => {
      const tx = db.transaction('accounts', edit ? 'readwrite' : 'readonly')
      const store = tx.objectStore('accounts')
      const read = store.get(owner)
      let state: Snapshot
      tx.oncomplete = () => resolve(state)
      tx.onabort = () => reject(tx.error ?? new Error('无法写入本机存储'))
      read.onsuccess = () => {
        state = read.result ?? { rows: [], revision: 0, queue: [] }
        if (!edit) return
        try {
          edit(state)
          store.put(state, owner)
        } catch (error) {
          tx.abort()
          reject(error)
        }
      }
    })
  }

  function close() {
    void connection?.then(db => db.close(), () => {})
  }
  return { access, close }
}
