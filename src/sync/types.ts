// All timestamps are epoch milliseconds. Only the adapter assigns identity and time.
export interface Item {
  id: string
  ownerId: string
  content: string
  isTodo: boolean
  done: boolean
  pinned: boolean
  createdAt: number
  updatedAt: number
  doneAt: number | null
  deletedAt: number | null
}

export type FilterType = 'all' | 'todo' | 'note'
export type SyncStatus = 'synced' | 'syncing' | 'offline'
export type AuthState =
  | { status: 'loading' }
  | { status: 'signedOut' }
  | { status: 'signedIn'; userId: string; email?: string }
  | { status: 'error'; error: Error }

export interface SyncActions {
  /** Trim on create/edit and reject empty input. Return the new ID only after the local write commits. */
  createItem(content: string, isTodo?: boolean): Promise<string>
  importBackup(text: string): Promise<number>
  updateContent(id: string, content: string): Promise<void>
  /** Converting to a note resets done and doneAt. */
  toggleTodo(id: string): Promise<void>
  /** Only for todos. Set or clear doneAt together with done. */
  toggleDone(id: string): Promise<void>
  togglePinned(id: string): Promise<void>
  softDelete(id: string): Promise<void>
  /** Return exactly the active completed todo IDs soft-deleted by this batch. */
  clearCompleted(): Promise<readonly string[]>
  /** Undo a single deletion or a batch, without restoring unrelated items. */
  restoreItems(ids: readonly string[]): Promise<void>
}

export interface SyncAdapter {
  useAuth(): AuthState
  sendMagicCode(email: string): Promise<void>
  verifyMagicCode(email: string, code: string): Promise<void>
  signOut(): Promise<void>
  /** Keep active and deleted records separate and scoped to the current account. */
  useItems(): {
    items: readonly Item[]
    deletedItems: readonly Item[]
    cacheStatus: 'loading' | 'ready' | 'error'
    status: SyncStatus
    lastSyncedAt: number | null
    pendingCount: number
    retrySync(): void
    actions: SyncActions
  }
}
