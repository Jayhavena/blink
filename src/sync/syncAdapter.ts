import { useMemo, useState } from 'react'
import { createClient } from './instantClient'
import { itemActions } from './itemActions'
import type { AuthState, Item, SyncAdapter, SyncStatus } from './types'

export function createSyncAdapter(appId: string): SyncAdapter {
  const db = createClient(appId)

  function useAuth(): AuthState {
    const { user, isLoading, error } = db.useAuth()
    if (isLoading) return { status: 'loading' }
    if (error) return { status: 'error', error: new Error('无法读取登录状态') }
    if (!user || user.isGuest) return { status: 'signedOut' }
    return { status: 'signedIn', userId: user.id }
  }

  function useItems() {
    const auth = useAuth()
    const ownerId = auth.status === 'signedIn' ? auth.userId : null
    const connection = db.useConnectionStatus()
    const [pending, setPending] = useState(0)
    const { data, error, isLoading } = db.useQuery(
      ownerId ? { items: { $: { where: { ownerId } } } } : null,
    )

    // The SDK can briefly return the previous query's cached snapshot on account change.
    const collection = useMemo(() => {
      const owned: Item[] = (data?.items ?? [])
        .filter(row => ownerId && row.ownerId === ownerId)
        .map(row => ({ ...row, doneAt: row.doneAt ?? null, deletedAt: row.deletedAt ?? null }))
      return {
        items: owned.filter(item => item.deletedAt == null),
        actions: itemActions(db, ownerId, owned, delta => setPending(count => count + delta)),
      }
    }, [data, ownerId])

    let status: SyncStatus = 'syncing'
    // At offline cold start, the SDK may still be opening its first connection.
    const offline = globalThis.navigator?.onLine === false || connection === 'closed' || connection === 'errored'
    if (!ownerId || error || offline) {
      status = 'offline'
    } else if (connection === 'authenticated' && !isLoading && !pending) {
      status = 'synced'
    }
    return { ...collection, status }
  }

  return {
    useAuth,
    useItems,
    async sendMagicCode(email) {
      await db.auth.sendMagicCode({ email: email.trim() })
    },
    async verifyMagicCode(email, code) {
      if (!/^\d{6}$/.test(code)) throw new Error('请输入 6 位数字验证码')
      await db.auth.signInWithMagicCode({ email: email.trim(), code })
    },
    async signOut() {
      await db.auth.signOut()
    },
  }
}

const appId = import.meta.env.VITE_INSTANT_APP_ID?.trim()
// Node tests and server rendering must never start a browser session.
export const syncAdapter = !import.meta.env.SSR && appId ? createSyncAdapter(appId) : null
