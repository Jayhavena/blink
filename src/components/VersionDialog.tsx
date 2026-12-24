import { useEffect, useRef, useState } from 'react'
import { RefreshCw, X } from 'lucide-react'
import { checkForUpdates, current, type UpdateStatus } from '../utils/updates'

const messages = {
  idle: '联网时自动检查，更新会在下次打开时生效。',
  checking: '正在检查更新…',
  current: '已是最新版本。',
  ready: '新版已下载，重新打开 Blink 即可使用。',
  offline: '当前已离线，联网后请重试。',
  unsupported: '当前环境不支持后台更新。',
  failed: '暂时无法确认更新，请稍后重试。',
}

export function VersionDialog({ onClose }: { onClose: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [status, setStatus] = useState<UpdateStatus | 'idle' | 'checking'>('idle')
  useEffect(() => { dialog.current?.showModal() }, [])
  const apkVersion = /\bBlinkAndroid\/(\d+\.\d+\.\d+)\b/.exec(navigator.userAgent)?.[1]
  const canUpdateApk = apkVersion && navigator.userAgent.split(' ').includes('BlinkApkUpdate/1')
  const webView = /Android.*; wv\)/i.test(navigator.userAgent)

  return (
    <dialog ref={dialog} onClose={onClose} aria-labelledby="versions"
      className="m-auto w-[min(90vw,360px)] rounded-2xl border border-neutral-200 bg-white p-5 text-sm text-inherit shadow-xl backdrop:bg-black/40 dark:border-neutral-700 dark:bg-neutral-900">
      <div className="mb-4 flex items-center justify-between">
        <h2 id="versions" className="text-base font-semibold">版本与更新</h2>
        <button aria-label="关闭" className="icon-button -my-2 -mr-2" onClick={() => dialog.current?.close()}>
          <X size={18} />
        </button>
      </div>
      <dl className="grid grid-cols-[auto_1fr] gap-2 text-neutral-600 dark:text-neutral-400">
        <dt>网页版本</dt><dd className="text-right">Blink {current.version}</dd>
        <dt>构建时间</dt><dd className="text-right">{new Date(current.build).toLocaleString('zh-CN')}</dd>
        {(webView || apkVersion) && <><dt>APK 版本</dt><dd className="text-right">{apkVersion ?? '长按桌面图标，查看应用信息'}</dd></>}
      </dl>
      <p role="status" className="mt-5 min-h-10 leading-5">{messages[status]}</p>
      <button disabled={status === 'checking' || status === 'unsupported'}
        className="mt-3 flex min-h-11 w-full items-center justify-center gap-2 rounded-xl bg-neutral-900 text-white disabled:opacity-60 dark:bg-neutral-100 dark:text-black"
        onClick={async () => {
          setStatus('checking')
          setStatus(await checkForUpdates())
        }}>
        <RefreshCw size={16} className={status === 'checking' ? 'motion-safe:animate-spin' : ''} />
        检查网页更新
      </button>
      {canUpdateApk ? (
        <a href="/__blink/check-apk"
          className="mt-3 flex min-h-11 items-center justify-center rounded-xl border border-neutral-400">
          检查 Android 安装包更新
        </a>
      ) : apkVersion && (
        <p className="mt-3 leading-5">此版 APK 需先手动覆盖安装一次支持应用内更新的同签名新版。网页更新不会升级 APK。</p>
      )}
    </dialog>
  )
}
