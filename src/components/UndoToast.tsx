import { useEffect, useState } from 'react'
import { Undo2 } from 'lucide-react'

export interface Notice {
  message: string
  ids?: readonly string[]
}

interface Props {
  notice: Notice
  restore: (ids: readonly string[]) => Promise<void>
  dismiss: () => void
}

export function UndoToast({ notice, restore, dismiss }: Props) {
  const [busy, setBusy] = useState(false)
  const [failed, setFailed] = useState(false)
  useEffect(() => {
    if (busy) return
    const timer = window.setTimeout(dismiss, 5000)
    return () => window.clearTimeout(timer)
  }, [busy, dismiss, notice])

  async function undo() {
    if (!notice.ids || busy) return
    setBusy(true)
    try {
      await restore(notice.ids)
      dismiss()
    } catch {
      setFailed(true)
      setBusy(false)
    }
  }

  return (
    <div className="absolute inset-x-0 bottom-3 z-10 mx-auto flex min-h-12 w-fit max-w-full items-center gap-5 rounded-xl bg-neutral-900 px-4 text-sm text-white shadow-lg dark:bg-neutral-100 dark:text-neutral-900">
      <span role="status">{failed ? '撤销失败' : notice.message}</span>
      {notice.ids && (
        <button className="flex min-h-11 items-center gap-1 font-medium" disabled={busy} onClick={undo}>
          <Undo2 size={16} />{failed ? '重试' : '撤销'}
        </button>
      )}
    </div>
  )
}
