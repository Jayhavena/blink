import { useSyncExternalStore } from 'react'
import { createClient, type SupabaseClient } from '@supabase/supabase-js'
import { connect } from './replica'
import type { AuthState, SyncAdapter } from './types'

export function createSyncAdapter(db: SupabaseClient, project: string, storageKey: string): SyncAdapter {
  let auth: AuthState = { status: 'loading' }
  let view: ReturnType<SyncAdapter['useItems']> | null = null
  let disconnect: (() => void) | undefined
  const listeners = new Set<() => void>()
  function subscribe(listener: () => void) {
    listeners.add(listener)
    return () => listeners.delete(listener)
  }
  function notify() {
    listeners.forEach(listener => listener())
  }

  function session(userId?: string, email?: string) {
    if (auth.status === 'signedIn' && auth.userId === userId) {
      if (email && auth.email !== email) {
        auth = { ...auth, email }
        notify()
      }
      return
    }
    disconnect?.()
    disconnect = undefined
    view = null
    if (!userId) {
      auth = { status: 'signedOut' }
      notify()
      return
    }
    auth = { status: 'signedIn', userId, email }
    disconnect = connect(db, project, userId, next => {
      view = next
      notify()
    })
  }

  // An expired token cannot be refreshed during an offline cold start.
  // The saved account only selects local data. The server still checks auth.uid().
  function offlineUser(): { id: string; email?: string } | undefined {
    if (navigator.onLine) return
    try {
      const saved = JSON.parse(localStorage.getItem(storageKey) ?? 'null')
      if (saved?.refresh_token && !saved.user?.is_anonymous && typeof saved.user?.id === 'string') {
        return { id: saved.user.id, email: typeof saved.user.email === 'string' ? saved.user.email : undefined }
      }
    } catch { /* Storage may be unavailable in private browsing. */ }
  }
  const cached = offlineUser()
  if (cached) session(cached.id, cached.email)
  db.auth.onAuthStateChange((event, current) => {
    const user = current && !current.user.is_anonymous ? current.user
      : event === 'INITIAL_SESSION' ? offlineUser() : undefined
    session(user?.id, user?.email)
  })

  return {
    useAuth: () => useSyncExternalStore(subscribe, () => auth),
    useItems: () => useSyncExternalStore(subscribe, () => view)!,
    async sendMagicCode(email) {
      const { error } = await db.auth.signInWithOtp({ email: email.trim() })
      if (error) throw error
    },
    async verifyMagicCode(email, code) {
      if (!/^\d{6}$/.test(code)) throw new Error('请输入 6 位数字验证码')
      const { data, error } = await db.auth.verifyOtp({ email: email.trim(), token: code, type: 'email' })
      if (error || !data.session) throw error ?? new Error('登录失败')
    },
    async signOut() {
      const { error } = await db.auth.signOut({ scope: 'local' })
      if (error) throw error
    },
  }
}

export function fromConfig(url?: string, key?: string) {
  if (!url || !key?.startsWith('sb_publishable_')) return null
  try {
    const { origin, protocol, hostname } = new URL(url)
    if (protocol !== 'https:' && !(protocol === 'http:' && ['localhost', '127.0.0.1'].includes(hostname))) {
      return null
    }
    const storageKey = 'blink:auth:' + origin
    const db = createClient(origin, key, {
      auth: { storageKey, detectSessionInUrl: false },
      db: { timeout: 15_000 },
    })
    return createSyncAdapter(db, origin, storageKey)
  } catch {
    return null
  }
}

export const syncAdapter = import.meta.env.SSR ? null : fromConfig(
  import.meta.env.VITE_SUPABASE_URL?.trim(),
  import.meta.env.VITE_SUPABASE_PUBLISHABLE_KEY?.trim(),
)
