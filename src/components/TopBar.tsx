import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from 'react'
import { Ellipsis, FileJson, FileText, History, Import, Info, LogOut, RefreshCw, Search, UserRound, X, Zap } from 'lucide-react'
import { DeletedDialog } from './DeletedDialog'
import { ImportDialog } from './ImportDialog'
import { VersionDialog } from './VersionDialog'
import type { FilterType, SyncAdapter } from '../sync/types'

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
  view: ReturnType<SyncAdapter['useItems']>
  userId: string
  email?: string
  onExport: (format: 'markdown' | 'json') => void
  onSignOut: () => void
}

export function TopBar({ filter, onFilter, query, onSearch, view, email, userId, onExport, onSignOut }: Props) {
  const { status } = view
  const [dialog, setDialog] = useState<'account' | 'versions' | 'import' | 'deleted' | null>(null)
  const close = () => setDialog(null)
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
            <button className="menu-action" onClick={() => setDialog('account')}><UserRound size={17} />账号与同步</button>
            <button className="menu-action" onClick={() => setDialog('deleted')}><History size={17} />最近删除</button>
            <button className="menu-action" onClick={() => setDialog('versions')}><Info size={17} />版本与更新</button>
            <button className="menu-action" onClick={() => onExport('markdown')}><FileText size={17} />导出 Markdown</button>
            <button className="menu-action" onClick={() => onExport('json')}><FileJson size={17} />导出 JSON</button>
            <button className="menu-action" onClick={() => setDialog('import')}><Import size={17} />导入 JSON 备份</button>
            <button className="menu-action" onClick={onSignOut}><LogOut size={17} />退出登录</button>
          </ActionMenu>
          {dialog === 'account' && <AccountDialog email={email} view={view} onClose={close} />}
          {dialog === 'deleted' && <DeletedDialog view={view} onClose={close} />}
          {dialog === 'versions' && <VersionDialog onClose={close} />}
          {dialog === 'import' && <ImportDialog userId={userId} view={view} onClose={close} />}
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

function AccountDialog({ email, view, onClose }: Pick<Props, 'email' | 'view'> & { onClose: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null)
  const { status, lastSyncedAt, pendingCount, retrySync, cacheStatus } = view
  useEffect(() => { dialog.current?.showModal() }, [])

  return (
    <dialog ref={dialog} onClose={onClose} aria-labelledby="account-title"
      className="m-auto w-[min(90vw,360px)] rounded-2xl border border-neutral-200 bg-white p-5 text-sm text-inherit shadow-xl backdrop:bg-black/40 dark:border-neutral-700 dark:bg-neutral-900">
      <div className="mb-4 flex items-center justify-between">
        <h2 id="account-title" className="text-base font-semibold">账号与同步</h2>
        <button aria-label="关闭" className="icon-button -my-2 -mr-2" onClick={() => dialog.current?.close()}><X size={18} /></button>
      </div>
      <p className="break-all font-medium"><bdi>{email || '暂时无法获取邮箱'}</bdi></p>
      <dl className="my-5 grid grid-cols-[auto_1fr] gap-3 border-t border-neutral-200 pt-4 text-neutral-600 dark:border-neutral-700 dark:text-neutral-400">
        <dt>同步状态</dt><dd className="text-right" role="status">{statuses[status]}</dd>
        <dt>待同步操作</dt><dd className="text-right">{cacheStatus === 'ready' ? pendingCount + ' 项' : '—'}</dd>
        <dt>本机上次同步</dt><dd className="text-right">{lastSyncedAt ? new Date(lastSyncedAt).toLocaleString('zh-CN') : '暂无记录'}</dd>
      </dl>
      {status === 'offline' && <p className="mb-3 leading-6">{cacheStatus === 'error'
        ? '无法读取本机记录，请检查存储权限后重试。' : '请检查网络。连接恢复后会自动重试。'}</p>}
      <button className="flex min-h-11 w-full items-center justify-center gap-2 rounded-xl bg-neutral-900 text-white disabled:opacity-60 dark:bg-neutral-100 dark:text-black"
        disabled={status === 'syncing'} onClick={retrySync}>
        <RefreshCw size={16} className={status === 'syncing' ? 'motion-safe:animate-spin' : ''} />
        {status === 'offline' ? '重试同步' : status === 'syncing' ? '同步中…' : '立即同步'}
      </button>
    </dialog>
  )
}
