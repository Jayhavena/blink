import { useCallback, useEffect, useRef, useState } from 'react'
import { AuthGate } from './components/AuthGate'
import { Composer } from './components/Composer'
import { ItemSections } from './components/ItemSections'
import { ShareDialog, type PendingShare } from './components/ShareDialog'
import { TopBar } from './components/TopBar'
import { UndoToast, type Notice } from './components/UndoToast'
import { syncAdapter } from './sync/syncAdapter'
import type { FilterType, SyncAdapter } from './sync/types'
import { localDraft } from './utils/draftRecovery'
import { downloadItems } from './utils/exportData'

interface WorkspaceProps {
  adapter: SyncAdapter
  userId: string
  email?: string
  share: PendingShare | null
}

function Workspace({ adapter, userId, email, share }: WorkspaceProps) {
  const view = adapter.useItems()
  const { items, cacheStatus, status, actions } = view
  const [filter, setFilter] = useState<FilterType>('all')
  const [asTodo, setAsTodo] = useState(() => localDraft(userId).todo)
  const [query, setQuery] = useState('')
  const [notices, setNotices] = useState<Notice[]>([])
  const [added, setAdded] = useState<{ id: string; todo: boolean } | null>(null)
  useEffect(() => {
    if (!added) return
    const timer = window.setTimeout(() => setAdded(null), 1600)
    return () => window.clearTimeout(timer)
  }, [added])
  // A restore here or on a second device also invalidates the corresponding undo.
  useEffect(() => {
    setNotices(current => {
      if (!current.some(notice => notice.ids)) return current
      const deleted = new Set(view.deletedItems.map(item => item.id))
      return current.filter(notice => !notice.ids || notice.ids.some(id => deleted.has(id)))
    })
  }, [view.deletedItems])
  const nextId = useRef(0)
  const list = useRef<HTMLDivElement>(null)
  const dismiss = useCallback((id: number) => {
    setNotices(current => current.filter(notice => notice.id !== id))
  }, [])

  function notify(message: string, ids?: readonly string[], duration?: number) {
    const notice = { id: nextId.current++, message, ids, duration }
    setNotices(current => [...current, notice])
  }

  function signOut() {
    if (status !== 'synced' && !window.confirm(
      '更改可能尚未同步。退出后请在本机重新登录同一账号继续同步，期间请勿清除浏览器数据。仍要退出登录吗？',
    )) return
    adapter.signOut().catch(() => notify('退出失败，请重试。'))
  }

  function reveal(id: string, todo: boolean, shared = false) {
    setQuery('')
    if (filter !== 'all' && (filter === 'todo') !== todo) setFilter(shared ? 'all' : todo ? 'todo' : 'note')
    setAdded({ id, todo })
  }

  function search(value: string) {
    setAdded(null)
    setQuery(value)
    list.current?.scrollTo(0, 0)
  }

  function select(value: FilterType) {
    setAdded(null)
    setFilter(value)
    setAsTodo(value === 'todo')
    list.current?.scrollTo(0, 0)
  }

  return (
    <div className="flex min-h-0 flex-1 flex-col px-4 sm:px-6">
      <TopBar userId={userId} filter={filter} onFilter={select} query={query} onSearch={search} view={view} email={email}
        onExport={format => {
          if (cacheStatus !== 'ready' || (!items.length && status !== 'synced')) {
            notify('记录尚未加载完成，请稍后再导出。')
            return
          }
          try {
            downloadItems(items, format)
          } catch {
            notify('导出失败，请检查浏览器的下载权限。')
          }
        }}
        onSignOut={signOut}
      />
      {share && <ShareDialog share={share} createItem={actions.createItem} onSaved={(id, todo) => reveal(id, todo, true)} />}
      <Composer userId={userId} createItem={actions.createItem} asTodo={asTodo}
        onRestoreMode={setAsTodo} onToggle={() => setAsTodo(value => !value)}
        onSaved={id => reveal(id, asTodo)} />
      <span className="sr-only" role="status">
        {added && <span key={added.id}>{added.todo ? '已添加待办' : '已添加灵感'}</span>}
      </span>
      <div className="relative min-h-0 flex-1">
        <div ref={list} className="-mx-2 h-full overflow-y-auto overscroll-contain px-2">
          <ItemSections items={items} cacheStatus={cacheStatus} status={status} addedId={added?.id}
            filter={filter} query={query} actions={actions}
            onNotify={(message, duration) => notify(message, undefined, duration)}
            onDeleted={ids => {
              if (ids.length) notify(ids.length === 1 ? '已删除' : `已删除 ${ids.length} 条`, ids)
            }} />
        </div>
        <div className="pointer-events-none absolute inset-x-0 bottom-3 z-10 flex max-h-full flex-col items-center gap-2 overflow-y-auto">
          {notices.map(notice => (
            <UndoToast key={notice.id} notice={notice} restore={actions.restoreItems} dismiss={dismiss} />
          ))}
        </div>
      </div>
    </div>
  )
}

export default function App({ adapter = syncAdapter }: { adapter?: SyncAdapter | null }) {
  return (
    <main className="mx-auto flex h-[100dvh] max-w-[680px] flex-col overflow-y-auto pb-[env(safe-area-inset-bottom)]">
      <AuthGate adapter={adapter}>
        {(session, userId, share, email) => <Workspace share={share} email={email} key={userId} adapter={session} userId={userId} />}
      </AuthGate>
    </main>
  )
}
