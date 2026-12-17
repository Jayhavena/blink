import { useCallback, useRef, useState } from 'react'
import { AuthGate } from './components/AuthGate'
import { Composer } from './components/Composer'
import { ItemSections } from './components/ItemSections'
import { TopBar } from './components/TopBar'
import { UndoToast, type Notice } from './components/UndoToast'
import { syncAdapter } from './sync/syncAdapter'
import type { FilterType, SyncAdapter } from './sync/types'
import { downloadItems } from './utils/exportData'

function Workspace({ adapter, userId }: { adapter: SyncAdapter; userId: string }) {
  const { items, status, actions } = adapter.useItems()
  const [filter, setFilter] = useState<FilterType>('all')
  const [query, setQuery] = useState('')
  const [notice, setNotice] = useState<Notice | null>(null)
  const list = useRef<HTMLDivElement>(null)
  const dismiss = useCallback(() => setNotice(current => current === notice ? null : current), [notice])

  function showError(message: string) {
    setNotice({ message })
  }

  function search(value: string) {
    setQuery(value)
    list.current?.scrollTo(0, 0)
  }

  function select(value: FilterType) {
    setFilter(value)
    list.current?.scrollTo(0, 0)
  }

  return (
    <div className="flex min-h-0 flex-1 flex-col px-4 sm:px-6">
      <TopBar filter={filter} onFilter={select} query={query} onSearch={search} status={status}
        onExport={format => {
          try {
            downloadItems(items, format)
          } catch {
            showError('导出失败，请检查浏览器的下载权限。')
          }
        }}
        onSignOut={() => adapter.signOut().catch(() => showError('退出失败，请重试。'))}
      />
      <Composer userId={userId} createItem={actions.createItem} onSaved={isTodo => {
        search('')
        if (filter !== 'all') select(isTodo ? 'todo' : 'note')
      }} />
      <div className="relative min-h-0 flex-1">
        <div ref={list} className="-mx-2 h-full overflow-y-auto overscroll-contain px-2">
          <ItemSections items={items} filter={filter} query={query} actions={actions} onError={showError}
            onDeleted={ids => {
              if (ids.length) setNotice({ ids, message: ids.length === 1 ? '已删除' : `已删除 ${ids.length} 条` })
            }} />
        </div>
        {notice && <UndoToast key={notice.ids?.join() ?? notice.message} notice={notice}
          restore={actions.restoreItems} dismiss={dismiss} />}
      </div>
    </div>
  )
}

export default function App({ adapter = syncAdapter }: { adapter?: SyncAdapter | null }) {
  return (
    <main className="mx-auto flex h-[100dvh] max-w-[680px] flex-col overflow-y-auto pb-[env(safe-area-inset-bottom)]">
      <AuthGate adapter={adapter}>
        {(session, userId) => <Workspace key={userId} adapter={session} userId={userId} />}
      </AuthGate>
    </main>
  )
}
