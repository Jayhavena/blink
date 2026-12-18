import { useLayoutEffect, useRef, useState } from 'react'
import { ChevronDown, Lightbulb, Pencil, Pin, PinOff, Square, SquareCheck, Trash2 } from 'lucide-react'
import type { Item, SyncActions } from '../sync/types'
import { formatTime } from '../utils/timeFormat'
import { composing, useGrowingTextarea } from './Composer'
import { ItemText } from './ItemText'
import { ActionMenu } from './TopBar'

export interface RowActions {
  actions: SyncActions
  onError: (message: string) => void
  onDeleted: (ids: readonly string[]) => void
}

interface Props extends RowActions {
  item: Item
  pattern: RegExp | null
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

export function ItemRow({ item, pattern, now, pending, onToggle, actions, onDeleted, onError }: Props) {
  const [editing, setEditing] = useState(false)
  const text = useRef<HTMLDivElement>(null)
  const [long, setLong] = useState(false)
  const [expanded, setExpanded] = useState(false)
  const collapsible = long && !pattern && !editing
  const collapsed = collapsible && !expanded

  // Observe the full inner text, even while its wrapper clips it to four lines.
  useLayoutEffect(() => {
    const node = text.current
    if (!node || item.isTodo) return
    const measure = () => {
      const line = parseFloat(getComputedStyle(node).lineHeight)
      setLong(node.getBoundingClientRect().height > 4 * line + 0.5)
    }
    measure()
    const observer = new ResizeObserver(measure)
    observer.observe(node)
    return () => observer.disconnect()
  }, [editing, item.isTodo, item.content])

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
    <li className={`flex items-start ${item.isTodo ? 'py-1' : 'py-3'} ${collapsible ? 'cursor-pointer' : ''}`}
      onClick={event => {
        if (!collapsible || !(event.target instanceof Element)) return
        if (event.target.closest('a, button, textarea, .row-actions') || window.getSelection()?.toString()) return
        setExpanded(value => !value)
      }}>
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
            <div className="pb-1 pt-2.5 sm:pb-2.5">
              <div className={collapsed ? 'max-h-24 overflow-clip' : ''}>
                <div ref={text} tabIndex={long ? undefined : 0} role={long ? undefined : 'group'}
                  aria-label={long ? undefined : '编辑条目'}
                  className={`whitespace-pre-wrap break-words leading-6 ${long ? '' : 'cursor-text'} ${done ? 'text-neutral-500 line-through' : ''}`}
                  onClick={() => {
                    if (!long && !window.getSelection()?.toString()) setEditing(true)
                  }}
                  onFocus={event => {
                    if (collapsed && event.target.matches('a:focus-visible') &&
                      event.target.getBoundingClientRect().bottom > event.currentTarget.parentElement!.getBoundingClientRect().bottom) {
                      setExpanded(true)
                    }
                  }}
                  onKeyDown={event => {
                    if (!long && event.target === event.currentTarget && event.key === 'Enter') setEditing(true)
                  }}>
                  <ItemText content={item.content} pattern={pattern} />
                </div>
              </div>
              {collapsible && (
                <button type="button" aria-expanded={expanded} onClick={() => setExpanded(value => !value)}
                  className="-mb-1 mt-1 flex min-h-9 items-center gap-1 text-sm text-neutral-500 hover:text-black dark:text-neutral-400 dark:hover:text-white">
                  {expanded ? '收起' : '展开'}
                  <ChevronDown size={15} className={expanded ? 'rotate-180' : ''} />
                </button>
              )}
            </div>
          )}
        </div>
        <div className="flex shrink-0 items-center gap-2 pb-2 text-xs text-neutral-500 sm:h-11 sm:pb-0 dark:text-neutral-400">
          {item.pinned && <Pin size={13} fill="currentColor" aria-label="已置顶" />}
          <time dateTime={new Date(item.createdAt).toISOString()}>{formatTime(item.createdAt, now)}</time>
        </div>
      </div>
      <div className="row-actions -mr-2 ml-1">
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
