import { useLayoutEffect, useRef, useState } from 'react'
import { Lightbulb, SquareCheckBig } from 'lucide-react'
import type { SyncActions } from '../sync/types'

export interface PendingShare {
  text: string
  dismiss: () => void
}

export function sharedText(event: Pick<MessageEvent, 'source' | 'data'>): string | null {
  // Messages from window.postMessage have a source window, unlike the native host.
  if (event.source !== null || typeof event.data !== 'string' || !event.data.startsWith('blink-share:')) return null
  const value = event.data.slice('blink-share:'.length)
  return value.trim() ? value : null
}

// Android delivers a WebMessage to Blink's exact origin. Never put its content
// into the URL, clipboard, persistent composer draft, or sync queue on arrival.
export function useAndroidShare(userId?: string): PendingShare | null {
  const [text, setText] = useState('')
  const previousUser = useRef(userId)
  useLayoutEffect(() => {
    if (previousUser.current && previousUser.current !== userId) setText('')
    previousUser.current = userId
  }, [userId])

  useLayoutEffect(() => {
    if (!navigator.userAgent.includes('BlinkAndroid/')) return
    const root = document.documentElement
    root.dataset.blinkShare = text ? 'busy' : 'ready'
    function receive(event: MessageEvent) {
      if (root.dataset.blinkShare !== 'ready') return
      const value = sharedText(event)
      if (!value) return
      root.dataset.blinkShare = 'busy'
      setText(value)
    }
    window.addEventListener('message', receive)
    return () => {
      window.removeEventListener('message', receive)
      delete root.dataset.blinkShare
    }
  }, [text])

  if (!text || (previousUser.current && previousUser.current !== userId)) return null
  return { text, dismiss: () => setText('') }
}

interface Props {
  share: PendingShare
  createItem: SyncActions['createItem']
  onSaved: (id: string, todo: boolean) => void
}

export function ShareDialog({ share, createItem, onSaved }: Props) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [text, setText] = useState(share.text)
  const [todo, setTodo] = useState(false)
  const [saving, setSaving] = useState(false)
  const [failed, setFailed] = useState(false)
  useLayoutEffect(() => { dialog.current?.showModal() }, [])

  async function save() {
    if (saving || !text.trim()) return
    setSaving(true)
    setFailed(false)
    try {
      const id = await createItem(text.trim(), todo)
      onSaved(id, todo)
      share.dismiss()
    } catch {
      setSaving(false)
      setFailed(true)
    }
  }

  return (
    <dialog ref={dialog} data-blink-share-dialog="" aria-labelledby="share-title"
      onClose={share.dismiss} onCancel={event => { if (saving) event.preventDefault() }}
      className="m-auto max-h-[92dvh] w-[min(92vw,480px)] rounded-2xl border border-neutral-200 bg-white p-5 text-inherit shadow-xl backdrop:bg-black/50 dark:border-neutral-700 dark:bg-neutral-900">
      <h2 id="share-title" className="text-lg font-semibold">分享至 Blink</h2>
      <textarea aria-label="分享内容" value={text} disabled={saving} onChange={event => setText(event.target.value)}
        className="my-4 block h-[24dvh] min-h-20 w-full resize-none rounded-xl border border-neutral-200 bg-neutral-50 p-3 leading-6 dark:border-neutral-700 dark:bg-neutral-950" />
      <div className="flex gap-2" role="group" aria-label="记录类型">
        {[false, true].map(value => {
          const Icon = value ? SquareCheckBig : Lightbulb
          return (
            <button key={String(value)} onClick={() => setTodo(value)} disabled={saving} aria-pressed={todo === value}
              className="flex min-h-11 flex-1 items-center justify-center gap-2 rounded-xl border border-neutral-200 text-sm aria-pressed:border-current aria-pressed:bg-neutral-100 dark:border-neutral-700 dark:aria-pressed:border-current dark:aria-pressed:bg-neutral-800">
              <Icon size={17} />{value ? '待办' : '灵感'}
            </button>
          )
        })}
      </div>
      {failed && <p role="alert" className="mt-2 text-sm">未能保存，请检查内容和本机存储后重试。</p>}
      <div className="mt-5 flex gap-2 text-sm">
        <button className="min-h-11 flex-1 rounded-xl" disabled={saving} onClick={share.dismiss}>取消</button>
        <button className="min-h-11 flex-[2] rounded-xl bg-neutral-900 font-medium text-white disabled:opacity-40 dark:bg-neutral-100 dark:text-black"
          disabled={saving || !text.trim()} onClick={save}>{saving ? '保存中…' : '确认保存'}</button>
      </div>
    </dialog>
  )
}
