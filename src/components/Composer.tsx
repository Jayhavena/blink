import { useId, useLayoutEffect, useRef, useState, type KeyboardEvent } from 'react'
import { ArrowUp, Expand, Lightbulb, LoaderCircle, Maximize2, Minimize2, SquareCheckBig, X } from 'lucide-react'
import type { SyncActions } from '../sync/types'
import { persistDraft, recoverDraft } from '../utils/draftRecovery'
import { readDraft } from '../utils/draftStorage'

export function composing(event: KeyboardEvent<HTMLTextAreaElement>) {
  return event.nativeEvent.isComposing || event.nativeEvent.keyCode === 229
}

export function shouldSubmit(event: KeyboardEvent<HTMLTextAreaElement>) {
  return event.key === 'Enter' && (event.ctrlKey || event.metaKey)
    && !event.altKey && !event.shiftKey && !event.repeat && !composing(event)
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
  const sheet = useRef<HTMLDialogElement>(null)
  const largeField = useRef<HTMLTextAreaElement>(null)
  const inComposition = useRef(false)
  const inFlight = useRef(false)
  const latestDraft = useRef(draft)
  const [full, setFull] = useState(false)
  const sheetTitle = useId()
  const disabled = saving || !draft.trim()

  const touched = useRef(false)
  const mode = useRef(asTodo)
  useLayoutEffect(() => {
    let active = true
    void recoverDraft(userId).then(copy => {
      if (!copy || !active || touched.current) return
      mode.current = copy.todo
      latestDraft.current = copy.text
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

  function focusAtSelection(from: HTMLTextAreaElement | null, to: HTMLTextAreaElement | null) {
    if (!from || !to) return
    const { selectionStart, selectionEnd, selectionDirection } = from
    to.focus({ preventScroll: true })
    to.setSelectionRange(selectionStart, selectionEnd, selectionDirection)
  }

  function openSheet() {
    if (!sheet.current || sheet.current.open) return
    setFull(false)
    sheet.current.showModal()
    focusAtSelection(field.current, largeField.current)
  }

  function edit(text: string) {
    touched.current = true
    latestDraft.current = text
    setDraft(text)
    setError(persistDraft(userId, text, asTodo) ? '' : '无法保存本机草稿，请勿关闭页面。')
  }

  async function submit() {
    if (disabled || inFlight.current) return
    inFlight.current = true
    touched.current = true
    setSaving(true)
    setError('')
    try {
      const id = await createItem(draft.trim(), asTodo)
      // A later edit (including one in another tab) must survive a slow write.
      if (readDraft(userId) === draft && !persistDraft(userId, '', false)) setError('已保存，但无法清除本机草稿。')
      if (latestDraft.current === draft) {
        latestDraft.current = ''
        setDraft('')
        if (sheet.current?.open) sheet.current.close()
      }
      onSaved(id)
    } catch {
      setError('保存失败，请重试。')
    } finally {
      inFlight.current = false
      setSaving(false)
    }
  }

  function shortcut(event: KeyboardEvent<HTMLTextAreaElement>) {
    if (!shouldSubmit(event)) return
    event.preventDefault()
    void submit()
  }

  function actions(expanded: boolean) {
    return <>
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
          const input = expanded ? largeField : field
          input.current?.focus({ preventScroll: true })
          void submit()
        }}>
        {saving ? <LoaderCircle className="motion-safe:animate-spin" size={20} /> : <ArrowUp size={22} />}
      </button>
    </>
  }

  return (
    <div className="order-last shrink-0 py-3 sm:order-none sm:pb-5 sm:pt-1">
      <div className="flex items-end gap-1 rounded-2xl border border-neutral-300 bg-white p-2 pl-4 shadow-sm focus-within:border-neutral-500 dark:border-neutral-700 dark:bg-[#121212] dark:focus-within:border-neutral-400">
        <textarea ref={field} rows={1} value={draft} aria-label="快速记录"
          placeholder={asTodo ? '记下待办…' : '记下灵感…'}
          className="max-h-[30dvh] min-h-11 min-w-0 flex-1 resize-none bg-transparent py-2.5 leading-6 outline-none placeholder:text-neutral-500"
          onChange={event => edit(event.target.value)} onKeyDown={shortcut} />
        <button type="button" className="icon-button" aria-label="展开编辑器" title="展开编辑器"
          aria-haspopup="dialog" onMouseDown={event => event.preventDefault()} onClick={openSheet}>
          <Expand size={17} aria-hidden="true" />
        </button>
        {actions(false)}
      </div>
      {error && <p role="alert" className="mt-1 text-sm">{error}</p>}
      <dialog ref={sheet} aria-labelledby={sheetTitle}
        onCancel={event => { if (inComposition.current) event.preventDefault() }}
        onClose={() => {
          inComposition.current = false
          if (!sheet.current?.open && !document.querySelector('dialog[open]')) {
            focusAtSelection(largeField.current, field.current)
          }
        }}
        className={`inset-x-0 bottom-0 top-auto mx-auto mb-0 max-h-[100dvh] w-full max-w-[680px] flex-col overflow-hidden border border-neutral-300 bg-white px-4 pb-[max(0.75rem,env(safe-area-inset-bottom))] pt-[max(0.5rem,env(safe-area-inset-top))] text-inherit shadow-xl backdrop:bg-black/50 open:flex dark:border-neutral-700 dark:bg-[#121212] sm:inset-y-0 sm:my-auto ${full ? 'h-[100dvh]' : 'h-[55dvh] rounded-t-2xl sm:rounded-2xl'}`}>
        <div className="flex shrink-0 items-center gap-1">
          <h2 id={sheetTitle} className="mr-auto text-base font-semibold">写记录</h2>
          <button type="button" className="icon-button" aria-label={full ? '切换为半屏' : '切换为全屏'}
            title={full ? '切换为半屏' : '切换为全屏'}
            onMouseDown={event => event.preventDefault()} onClick={() => {
              setFull(value => !value)
              largeField.current?.focus({ preventScroll: true })
            }}>
            {full ? <Minimize2 size={18} /> : <Maximize2 size={18} />}
          </button>
          <button type="button" className="icon-button" aria-label="收起编辑器，保留草稿" title="收起并保留草稿"
            onClick={() => sheet.current?.close()}><X size={19} /></button>
        </div>
        <textarea ref={largeField} aria-label="展开编辑正文" value={draft}
          placeholder={asTodo ? '记下待办…' : '记下灵感…'}
          className="my-2 min-h-0 w-full flex-1 resize-none rounded-xl bg-neutral-50 p-3 text-base leading-7 outline-offset-2 dark:bg-neutral-900"
          onChange={event => edit(event.target.value)} onKeyDown={shortcut}
          onCompositionStart={() => { inComposition.current = true }}
          onCompositionEnd={() => { inComposition.current = false }} />
        {error && <p role="alert" className="mb-1 shrink-0 text-sm">{error}</p>}
        <div className="flex shrink-0 items-center justify-end gap-2">
          <span className="mr-auto text-xs text-neutral-600 dark:text-neutral-400">收起不会发送</span>
          {actions(true)}
        </div>
      </dialog>
    </div>
  )
}
