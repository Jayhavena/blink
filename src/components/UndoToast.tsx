import { useEffect, useState } from 'react'
import { Undo2 } from 'lucide-react'

export interface Notice {
  id: number
  message: string
  duration?: number
  ids?: readonly string[]
}

interface Props {
  notice: Notice
  restore: (ids: readonly string[]) => Promise<void>
  dismiss: (id: number) => void
}

export function UndoToast({ notice, restore, dismiss }: Props) {
  const [busy, setBusy] = useState(false)
  const [failed, setFailed] = useState(false)
  useEffect(() => {
    if (busy) return
    const timer = window.setTimeout(() => dismiss(notice.id), notice.duration ?? 5000)
    return () => window.clearTimeout(timer)
  }, [busy, dismiss, notice])

  async function undo() {
    if (!notice.ids || busy) return
    setBusy(true)
    try {
      await restore(notice.ids)
      dismiss(notice.id)
    } catch {
      setFailed(true)
      setBusy(false)
    }
  }

  return (
    <div className="pointer-events-auto flex min-h-12 max-w-full shrink-0 items-center gap-5 rounded-xl bg-neutral-900 px-4 text-sm text-white shadow-lg dark:bg-neutral-100 dark:text-neutral-900">
      <span role="status">{failed ? '撤销失败' : notice.message}</span>
      {notice.ids && (
        <button className="flex min-h-11 items-center gap-1 font-medium" disabled={busy} onClick={undo}>
          <Undo2 size={16} />{failed ? '重试' : '撤销'}
        </button>
      )}
    </div>
  )
}
