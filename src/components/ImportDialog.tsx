import { useEffect, useRef, useState } from 'react'
import { FileJson, X } from 'lucide-react'
import { maxBackupBytes, missingItems, parseBackup } from '../sync/backup'
import type { Item, SyncAdapter } from '../sync/types'

interface Props {
  userId: string
  view: ReturnType<SyncAdapter['useItems']>
  onClose: () => void
}

export function ImportDialog({ userId, view, onClose }: Props) {
  const dialog = useRef<HTMLDialogElement>(null)
  const input = useRef<HTMLInputElement>(null)
  const [text, setText] = useState('')
  const [preview, setPreview] = useState<Item[] | null>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [imported, setImported] = useState<number | null>(null)
  const webView = /Android.*; wv\)/i.test(navigator.userAgent)
  const ready = view.cacheStatus === 'ready' && view.status === 'synced'
  const count = preview ? missingItems(preview, view.items).length : 0
  useEffect(() => { dialog.current?.showModal() }, [])

  function inspect(value: string) {
    setError('')
    try {
      setPreview(parseBackup(value, userId))
      setText(value)
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : '无法读取备份。')
    }
  }

  async function read(file: File) {
    if (file.size > maxBackupBytes) return setError('备份超过 10 MB，请选择较小的文件。')
    setBusy(true)
    try {
      const bytes = await file.arrayBuffer()
      inspect(new TextDecoder('utf-8', { fatal: true }).decode(bytes))
    } catch {
      setError('无法读取文件，请选择 UTF-8 编码的 JSON 备份。')
    } finally {
      setBusy(false)
    }
  }

  async function restore() {
    if (busy || !ready || !count) return
    setBusy(true)
    setError('')
    try {
      setImported(await view.actions.importBackup(text))
      setText('')
      setPreview(null)
    } catch {
      setError('导入失败，请检查本机存储空间后重试。')
    } finally {
      setBusy(false)
    }
  }

  const primary = 'flex min-h-11 w-full items-center justify-center gap-2 rounded-xl bg-neutral-900 font-medium text-white disabled:opacity-50 dark:bg-neutral-100 dark:text-black'
  return (
    <dialog ref={dialog} onClose={onClose} onCancel={event => { if (busy) event.preventDefault() }}
      aria-labelledby="import-title"
      className="m-auto max-h-[90dvh] w-[min(90vw,380px)] rounded-2xl border border-neutral-200 bg-white p-5 text-sm text-inherit shadow-xl backdrop:bg-black/40 dark:border-neutral-700 dark:bg-neutral-900">
      <div className="mb-4 flex items-center justify-between">
        <h2 id="import-title" className="text-base font-semibold">导入 JSON 备份</h2>
        <button aria-label="关闭" className="icon-button -my-2 -mr-2" disabled={busy} onClick={onClose}><X size={18} /></button>
      </div>
      {imported !== null ? (
        <>
          <p role="status" className="mb-5 leading-6">{imported
            ? `已在本机新增 ${imported} 条记录。${view.status === 'synced' ? '已同步。' : '联网后会自动同步。'}`
            : '所有记录都已存在，未新增内容。'}</p>
          <button className={primary} onClick={onClose}>完成</button>
        </>
      ) : preview ? (
        <>
          <p className="leading-6">共 {preview.length} 条有效记录，跳过 {preview.length - count} 条重复记录。</p>
          <p className="mb-4 mt-2 leading-6 text-neutral-600 dark:text-neutral-400">仅新增缺少的记录，保留原时间、置顶和完成状态。现有内容不会被覆盖。</p>
          {!ready && <p role="status" className="mb-3">请等待本机同步完成后再导入，以免重复。</p>}
          <button className={primary} disabled={busy || !ready || !count} onClick={restore}>
            {busy ? '正在导入…' : count ? `确认导入 ${count} 条` : '没有新记录'}
          </button>
          <button className="mt-1 min-h-11 w-full" disabled={busy}
            onClick={() => { setPreview(null); setText(''); setError('') }}>重新选择</button>
        </>
      ) : (
        <>
          <p className="mb-4 leading-6 text-neutral-600 dark:text-neutral-400">仅支持当前账号的 Blink JSON 备份，最大 10 MB。确认前不会写入数据。</p>
          {!webView && <>
            <input ref={input} type="file" aria-label="选择备份" className="hidden" accept=".json,application/json"
              onChange={event => {
                const file = event.target.files?.[0]
                event.target.value = ''
                if (file) void read(file)
              }} />
            <button className={primary} disabled={busy} onClick={() => input.current?.click()}>
              <FileJson size={17} />选择 JSON 文件
            </button>
          </>}
          <label className="mt-4 block">{webView ? '请从文件中复制并粘贴完整 JSON' : '或粘贴完整 JSON'}
            <textarea rows={4} value={text} disabled={busy} spellCheck={false} autoComplete="off"
              onChange={event => { setText(event.target.value); setError('') }}
              className="my-2 block w-full resize-none rounded-xl border border-neutral-300 bg-transparent p-3 text-base dark:border-neutral-700" />
          </label>
          <button className={webView ? primary : 'min-h-11 w-full rounded-xl bg-neutral-100 disabled:opacity-50 dark:bg-neutral-800'}
            disabled={busy || !text.trim()} onClick={() => inspect(text)}>预览导入</button>
        </>
      )}
      {error && <p className="mt-3 leading-6" role="alert">{error}</p>}
    </dialog>
  )
}
