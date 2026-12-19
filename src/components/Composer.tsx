import { useLayoutEffect, useRef, useState, type KeyboardEvent } from 'react'
import { ArrowUp, Lightbulb, LoaderCircle, SquareCheckBig } from 'lucide-react'
import type { SyncActions } from '../sync/types'
import { persistDraft, recoverDraft } from '../utils/draftRecovery'
import { readDraft } from '../utils/draftStorage'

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
  asTodo: boolean
  onRestoreMode: (todo: boolean) => void
  onToggle: () => void
  onSaved: (id: string) => void
}

export function Composer({ userId, createItem, asTodo, onRestoreMode, onToggle, onSaved }: Props) {
  const [draft, setDraft] = useState(() => readDraft(userId))
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const field = useGrowingTextarea(draft)
  const disabled = saving || !draft.trim()

  const touched = useRef(false)
  const mode = useRef(asTodo)
  useLayoutEffect(() => {
    let active = true
    void recoverDraft(userId).then(copy => {
      if (!copy || !active || touched.current) return
      mode.current = copy.todo
      setDraft(copy.text)
      onRestoreMode(copy.todo)
    })
    return () => { active = false }
  }, [userId, onRestoreMode])

  useLayoutEffect(() => {
    if (mode.current === asTodo) return
    touched.current = true
    mode.current = asTodo
    if (draft && draft === readDraft(userId) && !persistDraft(userId, draft, asTodo)) {
      setError('无法保存本机草稿，请勿关闭页面。')
    }
  }, [asTodo, draft, userId])

  const Mode = asTodo ? SquareCheckBig : Lightbulb
  const sendLabel = asTodo ? '发送为待办' : '发送为灵感'

  async function submit() {
    if (disabled) return
    touched.current = true
    setSaving(true)
    setError('')
    try {
      const id = await createItem(draft.trim(), asTodo)
      // A later edit (including one in another tab) must survive a slow write.
      if (readDraft(userId) === draft && !persistDraft(userId, '', false)) setError('已保存，但无法清除本机草稿。')
      setDraft(current => current === draft ? '' : current)
      onSaved(id)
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
          placeholder={asTodo ? '记下待办…' : '记下灵感…'}
          className="max-h-[30dvh] min-h-11 min-w-0 flex-1 resize-none bg-transparent py-2.5 leading-6 outline-none placeholder:text-neutral-500"
          onChange={event => {
            const value = event.target.value
            touched.current = true
            setDraft(value)
            setError(persistDraft(userId, value, asTodo) ? '' : '无法保存本机草稿，请勿关闭页面。')
          }}
          onKeyDown={event => {
            if (event.key !== 'Enter' || composing(event) || event.shiftKey || event.altKey) return
            if (!event.ctrlKey && !event.metaKey) return
            event.preventDefault()
            if (!event.repeat) void submit()
          }}
        />
        <button type="button" aria-label={asTodo ? '当前为待办，切换为灵感' : '当前为灵感，切换为待办'}
          title={asTodo ? '切换为灵感' : '切换为待办'} disabled={saving}
          className={`flex h-11 shrink-0 items-center gap-1 rounded-xl px-2 text-xs ${asTodo
            ? 'bg-neutral-200 font-medium text-black dark:bg-neutral-700 dark:text-white'
            : 'text-neutral-600 dark:text-neutral-400'}`}
          onMouseDown={event => event.preventDefault()} onClick={onToggle}>
          <Mode size={17} aria-hidden="true" />{asTodo ? '待办' : '灵感'}
        </button>
        <button type="button" aria-label={sendLabel} title={sendLabel + ' (Ctrl / ⌘ + Enter)'}
          className="grid size-11 shrink-0 place-items-center rounded-xl bg-[#111] text-white disabled:opacity-40 dark:bg-[#ededed] dark:text-[#111]"
          disabled={disabled} onMouseDown={event => event.preventDefault()}
          onClick={() => {
            // Focus during the user gesture, before the asynchronous local write.
            field.current?.focus({ preventScroll: true })
            void submit()
          }}>
          {saving ? <LoaderCircle className="motion-safe:animate-spin" size={20} /> : <ArrowUp size={22} />}
        </button>
      </div>
      {error && <p role="alert" className="mt-1 text-sm">{error}</p>}
    </div>
  )
}
