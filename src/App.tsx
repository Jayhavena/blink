import { useState } from 'react'
import { LogOut, Zap } from 'lucide-react'
import { AuthGate } from './components/AuthGate'
import { syncAdapter } from './sync/syncAdapter'
import type { SyncAdapter } from './sync/types'

function Workspace({ adapter }: { adapter: SyncAdapter }) {
  const { items, status } = adapter.useItems()
  const [leaving, setLeaving] = useState(false)
  const [failed, setFailed] = useState(false)
  const label = { synced: '已同步', syncing: '同步中', offline: '同步不可用' }[status]

  async function signOut() {
    setLeaving(true)
    setFailed(false)
    try {
      await adapter.signOut()
    } catch {
      setFailed(true)
      setLeaving(false)
    }
  }

  return (
    <section className="mt-6 text-center">
      <p role="status">{label} · {items.length} 条记录</p>
      <button className="mt-5 inline-flex min-h-11 items-center gap-2 rounded-xl border border-neutral-300 px-5 text-sm dark:border-neutral-700" disabled={leaving} onClick={signOut}>
        <LogOut size={16} aria-hidden="true" />
        {leaving ? '正在退出…' : '退出登录'}
      </button>
      {failed && <p className="mt-3 text-sm" role="alert">退出失败，请重试。</p>}
    </section>
  )
}

export default function App({ adapter = syncAdapter }: { adapter?: SyncAdapter | null }) {
  return (
    <main className="mx-auto flex h-[100dvh] max-w-[680px] flex-col overflow-y-auto px-6 pb-[env(safe-area-inset-bottom)]">
      <div className="mx-auto my-auto w-full max-w-[352px] py-8">
        <h1 className="flex items-center justify-center gap-3 text-3xl font-semibold tracking-tight">
          <span className="grid size-10 place-items-center rounded-xl bg-[#111] text-white dark:bg-[#ededed] dark:text-[#111]">
            <Zap aria-hidden="true" fill="currentColor" size={23} />
          </span>
          Blink
        </h1>
        <AuthGate adapter={adapter}>
          {adapter && <Workspace adapter={adapter} />}
        </AuthGate>
      </div>
    </main>
  )
}
