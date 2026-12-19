import { useEffect, useMemo, useRef, useState } from 'react'
import { ChevronDown, ChevronRight, Inbox, SearchX } from 'lucide-react'
import type { FilterType, Item, SyncAdapter, SyncStatus } from '../sync/types'
import { searchPattern } from './ItemText'
import { ItemRow, type RowActions } from './ItemRow'

export function groupItems(items: readonly Item[], filter: FilterType, query: string) {
  const pattern = searchPattern(query)
  const todos: Item[] = []
  const notes: Item[] = []
  const completed: Item[] = []
  for (const item of items) {
    if (item.deletedAt != null || (pattern && !pattern.test(item.content))) continue
    if (item.isTodo && filter !== 'note') (item.done ? completed : todos).push(item)
    if (!item.isTodo && filter !== 'todo') notes.push(item)
  }
  const byPinThenTime = (a: Item, b: Item) => Number(b.pinned) - Number(a.pinned) || b.createdAt - a.createdAt
  todos.sort(byPinThenTime)
  notes.sort(byPinThenTime)
  completed.sort((a, b) => (b.doneAt ?? b.updatedAt) - (a.doneAt ?? a.updatedAt))
  return { todos, notes, completed }
}

interface Props extends RowActions {
  items: readonly Item[]
  cacheStatus: ReturnType<SyncAdapter['useItems']>['cacheStatus']
  status: SyncStatus
  filter: FilterType
  query: string
  addedId?: string
}

export function ItemSections({ items, cacheStatus, status, addedId, filter, query, actions, onDeleted, onNotify }: Props) {
  const [expanded, setExpanded] = useState(false)
  const [now, setNow] = useState(Date.now)
  const pattern = useMemo(() => searchPattern(query), [query])
  const { todos, notes, completed } = useMemo(() => groupItems(items, filter, query), [items, filter, query])

  // Timers belong to the session, not the filtered rows. A second tap cancels the write.
  const timers = useRef(new Map<string, number>())
  const [pending, setPending] = useState<ReadonlySet<string>>(new Set())
  useEffect(() => {
    const active = timers.current
    const tick = window.setInterval(() => setNow(Date.now()), 60_000)
    return () => {
      window.clearInterval(tick)
      active.forEach(timer => window.clearTimeout(timer))
      active.clear()
    }
  }, [])

  useEffect(() => {
    for (const [id, timer] of timers.current) {
      if (items.some(item => item.id === id && item.isTodo && !item.done && item.deletedAt == null)) continue
      window.clearTimeout(timer)
      timers.current.delete(id)
      setPending(new Set(timers.current.keys()))
    }
  }, [items])

  function toggle(item: Item) {
    const id = item.id
    const change = () => actions.toggleDone(id).catch(() => onNotify('待办状态未保存。'))
    const timer = timers.current.get(id)
    if (timer !== undefined) {
      window.clearTimeout(timer)
      timers.current.delete(id)
    } else if (item.done) {
      return change()
    } else {
      timers.current.set(id, window.setTimeout(() => {
        timers.current.delete(id)
        setPending(new Set(timers.current.keys()))
        void change()
      }, 500))
    }
    setPending(new Set(timers.current.keys()))
  }

  function list(rows: Item[]) {
    return (
      <ul className="divide-y divide-neutral-100 dark:divide-neutral-900">
        {rows.map(item => (
          <ItemRow key={item.id} item={item} added={addedId === item.id} pattern={pattern} now={now} pending={pending.has(item.id)}
            onToggle={() => toggle(item)} actions={actions} onNotify={onNotify} onDeleted={onDeleted} />
        ))}
      </ul>
    )
  }

  if (!todos.length && !notes.length && !completed.length) {
    if (!items.length && (cacheStatus !== 'ready' || status !== 'synced')) {
      const hint = cacheStatus === 'error' ? '暂时无法读取本机记录，请重试。'
        : cacheStatus === 'loading' ? '正在读取本机记录…'
        : status === 'offline' ? '本机暂无记录，联网后将继续同步。' : '正在同步记录…'
      return <p role="status" className="pt-[12dvh] text-center text-sm text-neutral-500 dark:text-neutral-400">{hint}</p>
    }
    const searching = Boolean(query.trim())
    const Icon = searching ? SearchX : Inbox
    return (
      <div className="flex flex-col items-center gap-3 pt-[12dvh] text-sm text-neutral-500 dark:text-neutral-400">
        <Icon size={32} strokeWidth={1.4} aria-hidden="true" />
        <p>{searching ? '没有匹配的记录' : filter === 'all' ? '写下第一条灵感或待办' : filter === 'todo' ? '暂无待办' : '暂无灵感'}</p>
      </div>
    )
  }

  const Chevron = expanded ? ChevronDown : ChevronRight
  return (
    <div className="space-y-6 pb-16 pt-2">
      {([['待办', todos], ['灵感', notes]] as const).map(([title, rows]) => rows.length > 0 && (
        <section key={title} aria-label={title}>
          <h2 className="mb-1 flex items-center gap-2 text-sm font-semibold">
            {title}<span className="text-xs font-normal tabular-nums text-neutral-500 dark:text-neutral-400">{rows.length}</span>
          </h2>
          {list(rows)}
        </section>
      ))}
      {completed.length > 0 && (
        <section aria-label="已完成" className="border-t border-neutral-200 dark:border-neutral-800">
          <div className="flex items-center justify-between text-sm text-neutral-600 dark:text-neutral-400">
            <button aria-expanded={expanded} className="flex min-h-12 items-center gap-1.5" onClick={() => setExpanded(!expanded)}>
              <Chevron size={16} />已完成 ({completed.length})
            </button>
            {expanded && !query.trim() && (
              <button className="min-h-11 text-xs" onClick={() => actions.clearCompleted()
                .then(onDeleted).catch(() => onNotify('清空失败，请重试。'))}>清空已完成</button>
            )}
          </div>
          {expanded && list(completed)}
        </section>
      )}
    </div>
  )
}
