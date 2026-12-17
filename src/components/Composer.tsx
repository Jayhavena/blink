import { useLayoutEffect, useRef, useState, type KeyboardEvent } from 'react'
import { ArrowUp, LoaderCircle, SquareCheckBig } from 'lucide-react'
import type { SyncActions } from '../sync/types'
import { clearDraft, readDraft, writeDraft } from '../utils/draftStorage'

export function composing(event: KeyboardEvent<HTMLTextAreaElement>) {
  return event.nativeEvent.isComposing || event.nativeEvent.keyCode === 229
}

export function useGrowingTextarea(value: string) {
  const ref = useRef<HTMLTextAreaElement>(null)
  useLayoutEffect(() => {
    const field = ref.current
    if (!field) return
    function resize() {
      if (!field) return
      field.style.height = 'auto'
      field.style.height = `${field.scrollHeight}px`
    }
    resize()
    window.addEventListener('resize', resize)
    return () => window.removeEventListener('resize', resize)
  }, [value])
  return ref
}

interface Props {
  userId: string
  createItem: SyncActions['createItem']
  onSaved: (isTodo: boolean) => void
}

export function Composer({ userId, createItem, onSaved }: Props) {
  const [draft, setDraft] = useState(() => readDraft(userId))
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const field = useGrowingTextarea(draft)
  const disabled = saving || !draft.trim()

  async function submit(isTodo: boolean) {
    if (disabled) return
    setSaving(true)
    setError('')
    try {
      await createItem(draft.trim(), isTodo)
      // A later edit (including one in another tab) must survive a slow write.
      if (readDraft(userId) === draft && !clearDraft(userId)) setError('已保存，但无法清除本机草稿。')
      setDraft(current => current === draft ? '' : current)
      onSaved(isTodo)
    } catch {
      setError('保存失败，请重试。')
    } finally {
      setSaving(false)
    }
  }

  return (
    <div className="order-last shrink-0 py-3 sm:order-none sm:pb-5 sm:pt-1">
      <div className="flex items-end gap-1 rounded-2xl border border-neutral-300 bg-white p-2 pl-4 shadow-sm focus-within:border-neutral-500 dark:border-neutral-700 dark:bg-[#121212] dark:focus-within:border-neutral-400">
        <textarea
          ref={field}
          rows={1}
          value={draft}
          aria-label="快速记录"
          placeholder="记下灵感或待办…"
          className="max-h-[30dvh] min-h-11 min-w-0 flex-1 resize-none bg-transparent py-2.5 leading-6 outline-none placeholder:text-neutral-500"
          onChange={event => {
            const value = event.target.value
            setDraft(value)
            setError(writeDraft(userId, value) ? '' : '无法保存本机草稿，请勿关闭页面。')
          }}
          onKeyDown={event => {
            if (event.key !== 'Enter' || composing(event) || event.shiftKey) return
            event.preventDefault()
            if (!event.repeat) void submit(event.ctrlKey || event.metaKey)
          }}
        />
        <button type="button" aria-label="保存为待办" title="保存为待办 (Ctrl / ⌘ + Enter)"
          className="icon-button" disabled={disabled} onClick={() => submit(true)}>
          <SquareCheckBig size={20} />
        </button>
        <button type="button" aria-label="发送为灵感" title="发送为灵感 (Enter)"
          className="grid size-11 shrink-0 place-items-center rounded-xl bg-[#111] text-white disabled:opacity-40 dark:bg-[#ededed] dark:text-[#111]"
          disabled={disabled} onClick={() => submit(false)}>
          {saving ? <LoaderCircle className="motion-safe:animate-spin" size={20} /> : <ArrowUp size={22} />}
        </button>
      </div>
      {error && <p role="alert" className="mt-1 text-sm">{error}</p>}
    </div>
  )
}
