import { useLayoutEffect, useRef, useState } from 'react'
import { ChevronDown, Copy, Lightbulb, Pencil, Pin, PinOff, Square, SquareCheck, Trash2 } from 'lucide-react'
import type { Item, SyncActions } from '../sync/types'
import { formatTime } from '../utils/timeFormat'
import { composing, useGrowingTextarea } from './Composer'
import { ItemText } from './ItemText'
import { ActionMenu } from './TopBar'

export interface RowActions {
  actions: SyncActions
  onNotify: (message: string, duration?: number) => void
  onDeleted: (ids: readonly string[]) => void
}

interface Props extends RowActions {
  item: Item
  pattern: RegExp | null
  now: number
  added: boolean
  pending: boolean
  onToggle: () => void
}

function Editor({ item, actions, close }: { item: Item; actions: SyncActions; close: () => void }) {
  const [initial] = useState(item.content)
  const [text, setText] = useState(initial)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const field = useGrowingTextarea(text)
  const value = text.trim()
  const changedElsewhere = item.content !== initial && value !== item.content && value !== initial
  useLayoutEffect(() => {
    field.current?.focus()
    field.current?.setSelectionRange(initial.length, initial.length)
  }, [field, initial])

  async function save() {
    if (!value || saving) return
    if (value === initial || value === item.content) return close()
    setSaving(true)
    try {
      await actions.updateContent(item.id, value)
      close()
    } catch {
      setSaving(false)
      setError('编辑未保存，请重试。')
    }
  }

  return (
    <div className="py-1.5" onBlur={event => {
      if (!event.currentTarget.contains(event.relatedTarget) && !changedElsewhere && !error) void save()
    }}>
      <textarea ref={field} value={text} rows={1} aria-label="编辑内容" readOnly={saving}
        aria-invalid={!value}
        className="block max-h-[40dvh] w-full resize-none rounded-lg bg-neutral-100 px-3 py-2 leading-6 dark:bg-neutral-800"
        onChange={event => { setText(event.target.value); setError('') }}
        onKeyDown={event => {
          if (composing(event) || saving) return
          if (event.key === 'Escape') close()
          if (event.key === 'Enter' && (event.ctrlKey || event.metaKey)) {
            event.preventDefault()
            if (!changedElsewhere && !event.repeat) void save()
          }
        }} />
      {!value && <p role="status" className="mt-2 text-sm">内容不能为空，可取消以保留原文。</p>}
      {changedElsewhere && <p role="alert" className="mt-2 text-sm">其他设备已修改这条记录。继续保存会覆盖最新内容，取消可查看新版。</p>}
      {error && <p role="alert" className="mt-2 text-sm">{error}</p>}
      <div className="mt-2 flex justify-end gap-2 text-sm" onPointerDown={event => event.preventDefault()}>
        <button className="min-h-11 rounded-xl px-4" disabled={saving} onClick={close}>取消</button>
        <button className="min-h-11 rounded-xl bg-neutral-900 px-4 text-white disabled:opacity-40 dark:bg-neutral-100 dark:text-black"
          disabled={saving || !value} onClick={save}>{saving ? '保存中…' : changedElsewhere ? '仍然保存' : '保存'}</button>
      </div>
    </div>
  )
}

export function ItemRow({ item, added, pattern, now, pending, onToggle, actions, onDeleted, onNotify }: Props) {
  const [editing, setEditing] = useState(false)
  const text = useRef<HTMLDivElement>(null)
  const [isLong, setLong] = useState(false)
  const [expanded, setExpanded] = useState(false)
  const collapsible = isLong && !pattern && !editing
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

  const row = useRef<HTMLLIElement>(null)
  useLayoutEffect(() => {
    if (added) row.current?.scrollIntoView({ block: 'center', inline: 'nearest' })
  }, [added])

  const done = item.isTodo && (pending || item.done)
  const Check = done ? SquareCheck : Square
  const PinIcon = item.pinned ? PinOff : Pin
  const Convert = item.isTodo ? Lightbulb : Square

  async function copy() {
    try {
      await navigator.clipboard.writeText(item.content)
      onNotify('已复制', 1600)
    } catch {
      onNotify('复制失败，请检查剪贴板权限。')
    }
  }

  function togglePin() {
    actions.togglePinned(item.id).catch(() => onNotify('置顶状态未保存。'))
  }

  return (
    <li ref={row} className={`item-row ${added ? '-ml-2 rounded-lg bg-neutral-100 pl-2 dark:bg-neutral-800' : ''} -mr-2 flex items-start ${item.isTodo ? 'py-1' : 'py-3'} ${collapsible ? 'cursor-pointer' : ''}`}
      onClick={event => {
        if (!collapsible || !(event.target instanceof Element)) return
        if (event.target.closest('a, button, textarea, .row-actions') || window.getSelection()?.toString()) return
        setExpanded(value => !value)
      }}>
      {item.isTodo && (
        <button className="-ml-2 mr-0.5 grid size-11 shrink-0 place-items-center text-neutral-500"
          role="checkbox" aria-checked={done} aria-label={item.content} disabled={editing} onClick={onToggle}>
          <Check size={20} strokeWidth={1.7} />
        </button>
      )}
      <div className="grid min-w-0 flex-1 grid-cols-[minmax(0,1fr)_auto] items-start sm:grid-cols-[minmax(0,1fr)_auto_auto]">
        <div className="min-w-0">
          {editing ? (
            <Editor item={item} actions={actions} close={() => setEditing(false)} />
          ) : (
            <div className="pb-1 pt-2.5 sm:pb-2.5">
              <div className={collapsed ? 'max-h-24 overflow-clip' : ''}
                onFocus={event => {
                  if (!collapsed || !event.target.matches('a:focus-visible')) return
                  if (event.target.getBoundingClientRect().bottom > event.currentTarget.getBoundingClientRect().bottom) {
                    setExpanded(true)
                  }
                }}>
                <div ref={text} tabIndex={isLong ? undefined : 0} role={isLong ? undefined : 'group'}
                  aria-label={isLong ? undefined : '编辑条目'}
                  className={`whitespace-pre-wrap break-words leading-6 ${isLong ? '' : 'cursor-text'} ${done ? 'text-neutral-500 line-through' : ''}`}
                  onClick={() => {
                    if (!isLong && !window.getSelection()?.toString()) setEditing(true)
                  }}
                  onKeyDown={event => {
                    if (!isLong && event.target === event.currentTarget && event.key === 'Enter') setEditing(true)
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
        {!editing && <div className="row-time flex items-center gap-2 pb-2 text-xs text-neutral-500 sm:col-start-2 sm:row-start-1 sm:ml-3 sm:h-11 sm:pb-0 dark:text-neutral-400">
          {item.pinned && <Pin size={13} fill="currentColor" aria-label="已置顶" />}
          {added ? <span>已添加</span> : (
            <time dateTime={new Date(item.createdAt).toISOString()}>{formatTime(item.createdAt, now)}</time>
          )}
        </div>}
        {!editing && <div className="row-actions col-start-2 row-start-1 ml-1 flex items-center sm:col-start-3">
          <button type="button" aria-label="复制" title="复制" className="quick-action icon-button w-9" onClick={copy}>
            <Copy size={17} />
          </button>
          <button type="button" aria-label={item.pinned ? '取消置顶' : '置顶'} title={item.pinned ? '取消置顶' : '置顶'}
            className="quick-action icon-button w-9" onClick={togglePin}>
            <PinIcon size={17} />
          </button>
          <ActionMenu label="条目操作">
            <button className="menu-action" onClick={() => setEditing(true)}>
              <Pencil size={16} />编辑
            </button>
            <button className="menu-action" onClick={copy}>
              <Copy size={16} />复制
            </button>
            <button className="menu-action" onClick={togglePin}>
              <PinIcon size={16} />{item.pinned ? '取消置顶' : '置顶'}
            </button>
            <button className="menu-action" onClick={() => actions.toggleTodo(item.id).catch(() => onNotify('转换失败，请重试。'))}>
              <Convert size={16} />{item.isTodo ? '转为灵感' : '转为待办'}
            </button>
            <button className="menu-action" onClick={() => actions.softDelete(item.id)
              .then(() => onDeleted([item.id])).catch(() => onNotify('删除失败，请重试。'))}>
              <Trash2 size={16} />删除
            </button>
          </ActionMenu>
        </div>}
      </div>
    </li>
  )
}
