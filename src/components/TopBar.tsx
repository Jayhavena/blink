import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { Ellipsis, FileJson, FileText, Info, LogOut, Search, X, Zap } from 'lucide-react'
import { VersionDialog } from './VersionDialog'
import type { FilterType, SyncStatus } from '../sync/types'

export function ActionMenu({ label, children }: { label: string; children: ReactNode }) {
  const trigger = useRef<HTMLButtonElement>(null)
  const panel = useRef<HTMLDivElement>(null)
  const [open, setOpen] = useState(false)

  useLayoutEffect(() => {
    const menu = panel.current
    if (!open || !menu) return
    function place() {
      if (!trigger.current || !panel.current) return
      const { right, top, bottom } = trigger.current.getBoundingClientRect()
      if (bottom <= 0 || top >= window.innerHeight) {
        setOpen(false)
        return
      }
      const above = top > window.innerHeight - bottom
      const space = above ? top : window.innerHeight - bottom
      Object.assign(panel.current.style, {
        right: Math.max(8, window.innerWidth - right) + 'px',
        top: above ? 'auto' : bottom + 'px',
        bottom: above ? window.innerHeight - top + 'px' : 'auto',
        maxHeight: Math.max(44, space - 8) + 'px',
      })
    }
    place()
    menu.querySelector('button')?.focus({ preventScroll: true })
    function close(event: Event) {
      const target = event.target
      if (target instanceof Node && (panel.current?.contains(target) || trigger.current?.contains(target))) return
      setOpen(false)
    }
    function escape(event: KeyboardEvent) {
      if (event.key === 'Escape') {
        setOpen(false)
        trigger.current?.focus({ preventScroll: true })
      }
    }
    document.addEventListener('pointerdown', close)
    document.addEventListener('focusin', close)
    document.addEventListener('keydown', escape)
    // Closing the soft keyboard can both scroll and resize the viewport.
    window.addEventListener('scroll', place, true)
    window.addEventListener('resize', place)
    return () => {
      document.removeEventListener('pointerdown', close)
      document.removeEventListener('focusin', close)
      document.removeEventListener('keydown', escape)
      window.removeEventListener('scroll', place, true)
      window.removeEventListener('resize', place)
    }
  }, [open])

  return (
    <>
      <button ref={trigger} aria-label={label} aria-expanded={open} className="icon-button"
        onMouseDown={event => event.preventDefault()} onClick={() => setOpen(value => !value)}>
        <Ellipsis size={20} />
      </button>
      {open && (
        <div ref={panel} role="group" aria-label={label}
          className="fixed z-20 w-44 overflow-y-auto rounded-xl border border-neutral-200 bg-white p-1.5 shadow-lg dark:border-neutral-700 dark:bg-neutral-900"
          onClick={() => {
            setOpen(false)
            trigger.current?.focus({ preventScroll: true })
          }}>
          {children}
        </div>
      )}
    </>
  )
}

const tabs = { all: '全部', todo: '待办', note: '灵感' } as const
const statuses = { synced: '已同步', syncing: '同步中', offline: '同步不可用' }

interface Props {
  filter: FilterType
  onFilter: (filter: FilterType) => void
  query: string
  onSearch: (query: string) => void
  status: SyncStatus
  onExport: (format: 'markdown' | 'json') => void
  onSignOut: () => void
}

export function TopBar({ filter, onFilter, query, onSearch, status, onExport, onSignOut }: Props) {
  const [versions, setVersions] = useState(false)
  const search = useRef<HTMLInputElement>(null)
  useEffect(() => {
    function focusSearch(event: KeyboardEvent) {
      if (event.isComposing || event.keyCode === 229 || event.altKey || event.defaultPrevented) return
      if (event.target instanceof HTMLElement && (event.target.isContentEditable || event.target.matches('input, textarea, select'))) return
      const mod = event.ctrlKey || event.metaKey
      if ((event.key === '/' && !mod) || (mod && event.key.toLowerCase() === 'k')) {
        event.preventDefault()
        search.current?.focus()
        search.current?.select()
      }
    }
    document.addEventListener('keydown', focusSearch)
    return () => document.removeEventListener('keydown', focusSearch)
  }, [])

  return (
    <header className="shrink-0 pb-3 pt-2 sm:pb-4 sm:pt-7">
      <div className="flex items-center justify-between">
        <h1 className="flex items-center gap-2 text-[22px] font-semibold tracking-tight">
          <span className="grid size-8 place-items-center rounded-[10px] bg-[#111] text-white dark:bg-[#ededed] dark:text-[#111]">
            <Zap size={19} fill="currentColor" aria-hidden="true" />
          </span>
          Blink
        </h1>
        <div className="-mr-2 flex items-center gap-2">
          <span role="status" title={statuses[status]} className="flex items-center gap-1.5 text-xs text-neutral-600 dark:text-neutral-400">
            <span className={`size-1.5 rounded-full ${status === 'synced' ? 'bg-emerald-600 dark:bg-emerald-400' : 'bg-neutral-400'} ${status === 'syncing' ? 'motion-safe:animate-pulse' : ''}`} />
            {statuses[status]}
          </span>
          <ActionMenu label="更多操作">
            <button className="menu-action" onClick={() => setVersions(true)}><Info size={17} />版本与更新</button>
            <button className="menu-action" onClick={() => onExport('markdown')}><FileText size={17} />导出 Markdown</button>
            <button className="menu-action" onClick={() => onExport('json')}><FileJson size={17} />导出 JSON</button>
            <button className="menu-action" onClick={onSignOut}><LogOut size={17} />退出登录</button>
          </ActionMenu>
          {versions && <VersionDialog onClose={() => setVersions(false)} />}
        </div>
      </div>
      <div className="mt-2 flex items-center justify-between gap-3 sm:mt-5">
        <div role="radiogroup" aria-label="筛选" className="flex shrink-0 rounded-xl bg-neutral-100 p-1 dark:bg-neutral-900">
          {(Object.keys(tabs) as FilterType[]).map(key => (
            <label key={key} className="relative cursor-pointer">
              <input type="radio" name="filter" className="peer absolute inset-0 size-full cursor-pointer opacity-0"
                checked={filter === key} onChange={() => onFilter(key)} />
              <span className="grid h-9 place-items-center rounded-lg px-2.5 text-sm text-neutral-600 peer-checked:bg-white peer-checked:font-medium peer-checked:text-black peer-checked:shadow-sm peer-focus-visible:ring-2 peer-focus-visible:ring-neutral-500 sm:px-4 dark:text-neutral-400 dark:peer-checked:bg-neutral-700 dark:peer-checked:text-white">
                {tabs[key]}
              </span>
            </label>
          ))}
        </div>
        <div className="flex h-10 min-w-0 max-w-[220px] flex-1 items-center gap-2 rounded-xl border border-neutral-200 pl-3 text-neutral-500 focus-within:border-neutral-500 dark:border-neutral-800 dark:focus-within:border-neutral-500">
          <Search className="shrink-0" size={16} aria-hidden="true" />
          <input ref={search} aria-label="搜索" placeholder="搜索" value={query}
            className="min-w-0 flex-1 bg-transparent text-[#111] outline-none placeholder:text-neutral-500 sm:text-sm dark:text-[#ededed]"
            onChange={event => onSearch(event.target.value)}
            onKeyDown={event => {
              if (event.key === 'Escape' && !event.nativeEvent.isComposing) onSearch('')
            }} />
          {query ? (
            <button className="grid size-10 shrink-0 place-items-center" aria-label="清除搜索" onClick={() => {
              onSearch('')
              search.current?.focus()
            }}><X size={16} /></button>
          ) : <kbd className="mr-2 hidden rounded border border-neutral-200 px-1.5 text-xs sm:block dark:border-neutral-700">/</kbd>}
        </div>
      </div>
    </header>
  )
}
