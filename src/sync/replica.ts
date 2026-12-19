import type { SupabaseClient } from '@supabase/supabase-js'
import { openCache } from './cache'
import { itemActions } from './itemActions'
import { reconcile, projectItems, type Row, type Snapshot } from './outbox'
import type { SyncAdapter, SyncStatus } from './types'

type View = ReturnType<SyncAdapter['useItems']>

// Realtime is a wake-up signal. Pull the durable revision stream on every
// reconnect as well, including deletions missed while the browser was asleep.
export async function exchange(db: SupabaseClient, owner: string, state: Snapshot) {
  const acknowledged = new Set<string>()
  // Checkpoint large imports so a lost response only retries one batch.
  for (const { request, ids, patch } of state.queue.slice(0, 32)) {
    const { error } = await db.rpc('blink_apply', {
      p_owner: owner, p_request: request, p_ids: ids, p_patch: patch,
    })
    if (error) throw error
    acknowledged.add(request)
  }
  const rows: Row[] = []
  let cursor = state.revision
  for (;;) {
    const { data, error } = await db.from('items').select('*')
      .eq('ownerId', owner).gt('revision', cursor).order('revision').limit(500)
    if (error) throw error
    if (!data.length) break
    for (const row of data as Row[]) {
      if (row.ownerId !== owner || !Number.isSafeInteger(row.revision) || row.revision <= cursor) {
        throw new Error('无效的同步记录')
      }
      rows.push(row)
      cursor = row.revision
    }
    if (data.length < 500) break
  }
  return { rows, acknowledged }
}

export function connect(db: SupabaseClient, project: string, owner: string, publish: (view: View) => void) {
  const { access: cache, close } = openCache(project, owner)
  let tabs: BroadcastChannel | undefined
  try {
    tabs = new BroadcastChannel('blink:' + project + ':' + owner)
  } catch { /* Restricted browser contexts can still sync through the server. */ }
  let stopped = false
  let busy = false
  let again = false
  let live = false
  let cacheStatus: View['cacheStatus'] = 'loading'
  let timer: number
  let pendingCount = 0
  const timeKey = 'blink:last-sync:' + project + ':' + owner
  let lastSyncedAt: number | null = null
  try {
    const saved = Number(localStorage.getItem(timeKey))
    if (saved > 0 && Number.isFinite(new Date(saved).getTime())) lastSyncedAt = saved
  } catch { /* Sync still works without the optional timestamp. */ }
  let records: Pick<View, 'items' | 'deletedItems'> = { items: [], deletedItems: [] }
  const actions = itemActions(async plan => {
    if (stopped) throw new Error('登录状态已变化')
    const saved = await cache(state => {
      if (stopped) throw new Error('登录状态已变化')
      const { items, deletedItems } = projectItems(state, owner)
      const op = plan(items, deletedItems)
      if (Array.isArray(op)) state.queue = state.queue.concat(op)
      else if (op) state.queue.push(op)
    })
    if (stopped) return
    show(saved)
    tabs?.postMessage('queued')
    wake()
  }, owner)

  function report(status: SyncStatus) {
    if (stopped) return
    publish({ ...records, actions, cacheStatus, pendingCount, lastSyncedAt, retrySync,
      status: navigator.onLine ? status : 'offline' })
  }

  function retrySync() {
    report('syncing')
    wake()
  }

  function show(state: Snapshot, status: SyncStatus = 'syncing') {
    if (stopped) return
    cacheStatus = 'ready'
    records = projectItems(state, owner)
    pendingCount = state.queue.length
    report(status)
  }

  function wake() {
    if (stopped) return
    window.clearTimeout(timer)
    if (busy) { again = true; return }
    void sync()
  }

  async function sync() {
    busy = true
    again = false
    let healthy = false
    try {
      const local = await cache()
      if (stopped) return
      if (cacheStatus !== 'ready' || !navigator.onLine || local.queue.length) show(local)
      if (!navigator.onLine) return
      const { rows, acknowledged } = await exchange(db, owner, local)
      if (stopped) return
      const changed = rows.length > 0 || acknowledged.size > 0
      const latest = changed
        ? await cache(state => reconcile(state, rows, acknowledged))
        : await cache()
      if (stopped) return
      if (changed) tabs?.postMessage('pulled')
      healthy = true
      if (!latest.queue.length && navigator.onLine) {
        lastSyncedAt = Date.now()
        try { localStorage.setItem(timeKey, String(lastSyncedAt)) } catch { /* In-memory only. */ }
      }
      show(latest, latest.queue.length ? 'syncing' : 'synced')
      if (latest.queue.length) again = true
    } catch {
      if (cacheStatus === 'loading') cacheStatus = 'error'
      report('offline')
    } finally {
      busy = false
      if (!stopped && navigator.onLine) {
        // Poll while Realtime is unavailable, and periodically heal missed events.
        timer = window.setTimeout(wake, again && healthy ? 0 : live && healthy ? 60_000 : 5_000)
      }
    }
  }

  const channel = db.channel('items:' + owner)
    .on('postgres_changes', {
      event: '*', schema: 'public', table: 'items', filter: 'ownerId=eq.' + owner,
    }, wake)
    .subscribe(status => {
      live = status === 'SUBSCRIBED'
      wake()
    })
  if (tabs) tabs.onmessage = wake
  function offline() {
    report('offline')
  }
  window.addEventListener('online', wake)
  window.addEventListener('offline', offline)
  window.addEventListener('focus', wake)
  report('syncing')
  wake()
  return () => {
    stopped = true
    window.clearTimeout(timer)
    window.removeEventListener('online', wake)
    window.removeEventListener('offline', offline)
    window.removeEventListener('focus', wake)
    tabs?.close()
    close()
    void db.removeChannel(channel)
  }
}
