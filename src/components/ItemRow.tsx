import { useLayoutEffect, useState } from 'react'
import { Lightbulb, Pencil, Pin, PinOff, Square, SquareCheck, Trash2 } from 'lucide-react'
import type { Item, SyncActions } from '../sync/types'
import { linkify } from '../utils/linkify'
import { formatTime } from '../utils/timeFormat'
import { composing, useGrowingTextarea } from './Composer'
import { ActionMenu } from './TopBar'

export interface RowActions {
  actions: SyncActions
  onError: (message: string) => void
  onDeleted: (ids: readonly string[]) => void
}

interface Props extends RowActions {
  item: Item
  now: number
  pending: boolean
  onToggle: () => void
}

function Editor({ initial, finish }: { initial: string; finish: (value: string) => void }) {
  const [text, setText] = useState(initial)
  const field = useGrowingTextarea(text)
  useLayoutEffect(() => {
    field.current?.focus()
    field.current?.setSelectionRange(initial.length, initial.length)
  }, [field, initial])
  return (
    <textarea ref={field} value={text} rows={1} aria-label="编辑内容"
      className="block max-h-[40dvh] w-full resize-none rounded-md bg-neutral-100 px-2 py-1 leading-6 dark:bg-neutral-800"
      onChange={event => setText(event.target.value)}
      onBlur={() => finish(text.trim())}
      onKeyDown={event => {
        if (composing(event)) return
        if (event.key === 'Escape') finish('')
        if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) {
          event.preventDefault()
          event.currentTarget.blur()
        }
      }} />
  )
}

export function ItemRow({ item, now, pending, onToggle, actions, onDeleted, onError }: Props) {
  const [editing, setEditing] = useState(false)
  const done = item.isTodo && (pending || item.done)
  const Check = done ? SquareCheck : Square
  const PinIcon = item.pinned ? PinOff : Pin
  const Convert = item.isTodo ? Lightbulb : Square

  function finish(value: string) {
    setEditing(false)
    if (value && value !== item.content) {
      actions.updateContent(item.id, value).catch(() => onError('编辑未保存，请重试。'))
    }
  }

  return (
    <li className="flex items-start py-1">
      {item.isTodo && (
        <button className="-ml-2 mr-0.5 grid size-11 shrink-0 place-items-center text-neutral-500"
          role="checkbox" aria-checked={done} aria-label={item.content} onClick={onToggle}>
          <Check size={20} strokeWidth={1.7} />
        </button>
      )}
      <div className="min-w-0 flex-1 sm:flex sm:items-start sm:gap-4">
        <div className="min-w-0 flex-1">
          {editing ? (
            <div className="py-1.5"><Editor initial={item.content} finish={finish} /></div>
          ) : (
            <div tabIndex={0} role="group" aria-label="编辑条目"
              className={`cursor-text whitespace-pre-wrap break-words pb-1 pt-2.5 leading-6 sm:pb-2.5 ${done ? 'text-neutral-500 line-through' : ''}`}
              onClick={() => {
                if (!window.getSelection()?.toString()) setEditing(true)
              }}
              onKeyDown={event => {
                if (event.target === event.currentTarget && event.key === 'Enter') setEditing(true)
              }}>
              {linkify(item.content).map((segment, index) => segment.type === 'url'
                ? <a key={index} href={segment.value} target="_blank" rel="noopener noreferrer"
                    className="underline decoration-neutral-400 underline-offset-4"
                    onClick={event => event.stopPropagation()}>{segment.value}</a>
                : segment.value)}
            </div>
          )}
        </div>
        <div className="flex shrink-0 items-center gap-2 pb-2 text-xs text-neutral-500 sm:h-11 sm:pb-0 dark:text-neutral-400">
          {item.pinned && <Pin size={13} fill="currentColor" aria-label="已置顶" />}
          <time dateTime={new Date(item.createdAt).toISOString()}>{formatTime(item.createdAt, now)}</time>
        </div>
      </div>
      <div className="-mr-2 ml-1">
        <ActionMenu label="条目操作">
          <button className="menu-action" onClick={() => setEditing(true)}>
            <Pencil size={16} />编辑
          </button>
          <button className="menu-action" onClick={() => actions.togglePinned(item.id).catch(() => onError('置顶状态未保存。'))}>
            <PinIcon size={16} />{item.pinned ? '取消置顶' : '置顶'}
          </button>
          <button className="menu-action" onClick={() => actions.toggleTodo(item.id).catch(() => onError('转换失败，请重试。'))}>
            <Convert size={16} />{item.isTodo ? '转为灵感' : '转为待办'}
          </button>
          <button className="menu-action" onClick={() => actions.softDelete(item.id)
            .then(() => onDeleted([item.id])).catch(() => onError('删除失败，请重试。'))}>
            <Trash2 size={16} />删除
          </button>
        </ActionMenu>
      </div>
    </li>
  )
}
