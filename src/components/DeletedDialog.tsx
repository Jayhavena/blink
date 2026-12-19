import { useEffect, useMemo, useRef, useState } from 'react'
import { History, RotateCcw, X } from 'lucide-react'
import type { Item, SyncAdapter } from '../sync/types'
import { formatTime } from '../utils/timeFormat'

type View = ReturnType<SyncAdapter['useItems']>

export function DeletedDialog({ view, onClose }: { view: View; onClose: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [busy, setBusy] = useState<string | null>(null)
  const [message, setMessage] = useState('')
  const { deletedItems, cacheStatus, status, actions } = view
  const rows = useMemo(() => [...deletedItems].sort((a, b) => b.deletedAt! - a.deletedAt!), [deletedItems])
  useEffect(() => { dialog.current?.showModal() }, [])

  async function restore(item: Item) {
    if (busy) return
    setBusy(item.id)
    setMessage('')
    try {
      await actions.restoreItems([item.id])
      setMessage(`已恢复到「${item.done ? '已完成' : item.isTodo ? '待办' : '灵感'}」`)
    } catch {
      setMessage('恢复失败，请重试。')
    } finally {
      setBusy(null)
    }
  }

  const hint = cacheStatus === 'error' ? '暂时无法读取本机记录。'
    : cacheStatus === 'loading' ? '正在读取本机记录…'
    : status === 'offline' ? '本机暂无删除记录，联网后会继续同步。'
    : status === 'syncing' ? '正在同步记录…' : '暂无删除记录'

  return (
    <dialog ref={dialog} onClose={onClose} aria-labelledby="deleted-title"
      className="m-auto max-h-[85dvh] w-[min(92vw,520px)] rounded-2xl border border-neutral-200 bg-white text-inherit shadow-xl backdrop:bg-black/40 dark:border-neutral-700 dark:bg-neutral-900">
      <div className="sticky top-0 border-b border-neutral-200 bg-white px-5 py-3 dark:border-neutral-800 dark:bg-neutral-900">
        <div className="flex items-center justify-between">
          <h2 id="deleted-title" className="flex items-center gap-2 font-semibold">
            <History size={18} />最近删除
            <span className="text-sm font-normal tabular-nums text-neutral-500">{rows.length}</span>
          </h2>
          <button className="icon-button -mr-2" aria-label="关闭" onClick={() => dialog.current?.close()}><X size={18} /></button>
        </div>
        <p role="status" className="text-sm text-neutral-600 dark:text-neutral-400">
          {message || '恢复后会回到原来的分组。'}{status === 'offline' && rows.length > 0 ? '联网后自动同步。' : ''}
        </p>
      </div>
      {rows.length === 0 ? (
        <p className="px-5 py-12 text-center text-sm text-neutral-500 dark:text-neutral-400">{hint}</p>
      ) : (
        <ul className="divide-y divide-neutral-200 px-5 dark:divide-neutral-800">
          {rows.map(item => (
            <li key={item.id} className="py-4">
              <p className="whitespace-pre-wrap break-words leading-6">{item.content}</p>
              <div className="mt-1 flex items-center justify-between gap-1">
                <span className="text-xs text-neutral-500 dark:text-neutral-400">
                  {item.done ? '已完成' : item.isTodo ? '待办' : '灵感'} · {formatTime(item.deletedAt!)}删除
                </span>
                <button disabled={busy !== null} onClick={() => restore(item)}
                  className="flex min-h-11 shrink-0 items-center gap-1.5 rounded-xl bg-neutral-100 px-3 text-sm font-medium disabled:opacity-50 dark:bg-neutral-800">
                  <RotateCcw size={15} />{busy === item.id ? '恢复中…' : '恢复'}
                </button>
              </div>
            </li>
          ))}
        </ul>
      )}
    </dialog>
  )
}
