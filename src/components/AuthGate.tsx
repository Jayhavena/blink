import { useState, type FormEvent, type ReactNode } from 'react'
import { ArrowRight, KeyRound, LoaderCircle, Mail, Zap } from 'lucide-react'
import { useAndroidShare, type PendingShare } from './ShareDialog'
import type { SyncAdapter } from '../sync/types'

type Login = Pick<SyncAdapter, 'sendMagicCode' | 'verifyMagicCode'>

function LoginForm({ adapter }: { adapter: Login | null }) {
  const [email, setEmail] = useState('')
  const [sentTo, setSentTo] = useState('')
  const [code, setCode] = useState('')
  const [pending, setPending] = useState(false)
  const [message, setMessage] = useState('')
  const verifying = Boolean(sentTo)
  const disabled = !adapter || pending

  async function send() {
    if (!adapter || pending) return
    const address = email.trim()
    setPending(true)
    setMessage('')
    try {
      await adapter.sendMagicCode(address)
      setSentTo(address)
      setCode('')
      if (verifying) setMessage('验证码已重新发送，请查看邮箱。')
    } catch {
      setMessage('验证码发送失败，请检查邮箱地址和网络后重试。')
    } finally {
      setPending(false)
    }
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!adapter || pending) return
    if (!verifying) return send()
    if (!/^\d{6}$/.test(code)) {
      setMessage('请输入 6 位数字验证码。')
      return
    }
    setPending(true)
    setMessage('')
    try {
      await adapter.verifyMagicCode(sentTo, code)
    } catch {
      setMessage('登录失败，请检查验证码和网络，或重新发送。')
    } finally {
      setPending(false)
    }
  }

  const Icon = verifying ? KeyRound : Mail
  return (
    <form onSubmit={submit} aria-busy={pending}>
      <p className="mt-3 break-words text-center text-sm leading-6 text-neutral-600 dark:text-neutral-400">
        {verifying ? <>验证码已发送至 <bdi>{sentTo}</bdi></> : '登录后，在设备间同步灵感与待办。'}
      </p>
      <label className="mt-8 block text-sm font-medium" htmlFor="credential">
        {verifying ? '6 位验证码' : '邮箱地址'}
      </label>
      <div className="mt-2 flex items-center gap-3 rounded-xl border border-neutral-300 px-4 focus-within:border-current focus-within:ring-1 focus-within:ring-current dark:border-neutral-700">
        <Icon aria-hidden="true" size={18} className="shrink-0 text-neutral-500" />
        <input
          key={verifying ? 'code' : 'email'}
          id="credential"
          className="h-12 min-w-0 flex-1 bg-transparent outline-none placeholder:text-neutral-500"
          type={verifying ? 'text' : 'email'}
          inputMode={verifying ? 'numeric' : 'email'}
          autoComplete={verifying ? 'one-time-code' : 'email'}
          autoCapitalize="none"
          spellCheck={false}
          placeholder={verifying ? '输入验证码' : '输入邮箱地址'}
          value={verifying ? code : email}
          onChange={event => {
            const value = event.target.value
            if (verifying) setCode(value.replace(/\s/g, ''))
            else setEmail(value)
            setMessage('')
          }}
          onKeyDown={event => {
            if (event.key === 'Enter' && (event.nativeEvent.isComposing || event.keyCode === 229)) {
              event.preventDefault()
            }
          }}
          required
          disabled={disabled}
        />
      </div>
      <button
        type="submit"
        disabled={disabled}
        className="mt-4 flex h-12 w-full items-center justify-center gap-2 rounded-xl bg-[#111] font-medium text-white disabled:opacity-50 dark:bg-[#ededed] dark:text-[#111]"
      >
        {verifying ? '登录' : '发送验证码'}
        {pending
          ? <LoaderCircle aria-hidden="true" className="motion-safe:animate-spin" size={18} />
          : <ArrowRight aria-hidden="true" size={18} />}
      </button>
      {verifying && (
        <div className="mt-2 flex justify-between text-sm">
          <button type="button" disabled={pending} className="min-h-11" onClick={() => {
            setSentTo('')
            setCode('')
            setMessage('')
          }}>更换邮箱</button>
          <button type="button" disabled={pending} className="min-h-11" onClick={send}>重新发送</button>
        </div>
      )}
      <p role="status" className="mt-4 text-center text-sm leading-6 text-neutral-600 empty:mt-0 dark:text-neutral-400">
        {adapter ? message : '尚未配置 VITE_SUPABASE_URL 和 VITE_SUPABASE_PUBLISHABLE_KEY，暂时无法登录。'}
      </p>
    </form>
  )
}

function LoginFrame({ children }: { children: ReactNode }) {
  return (
    <div className="mx-auto my-auto w-full max-w-[400px] px-6 py-8">
      <h1 className="flex items-center justify-center gap-3 text-3xl font-semibold tracking-tight">
        <span className="grid size-10 place-items-center rounded-xl bg-[#111] text-white dark:bg-[#ededed] dark:text-[#111]">
          <Zap aria-hidden="true" fill="currentColor" size={23} />
        </span>
        Blink
      </h1>
      {children}
    </div>
  )
}

interface GateProps {
  adapter: SyncAdapter | null
  children: (adapter: SyncAdapter, userId: string, share: PendingShare | null, email?: string) => ReactNode
}

function Session({ adapter, children }: GateProps & { adapter: SyncAdapter }) {
  const auth = adapter.useAuth()
  const share = useAndroidShare(auth.status === 'signedIn' ? auth.userId : undefined)
  if (auth.status === 'signedIn') return children(adapter, auth.userId, share, auth.email)

  return (
    <LoginFrame>
      {auth.status === 'loading' && <p className="mt-6 text-center" role="status">正在读取登录状态…</p>}
      {auth.status === 'error' && (
        <div className="mt-6 text-center">
          <p role="alert">无法读取登录状态，请检查浏览器存储和网络。</p>
          <button className="mt-2 min-h-11 underline" onClick={() => window.location.reload()}>重试</button>
        </div>
      )}
      {share && (
        <div className="mt-5 flex items-center justify-between gap-2 rounded-xl bg-neutral-100 px-3 text-sm dark:bg-neutral-900">
          <p role="status">登录后可确认分享内容</p>
          <button className="min-h-11 shrink-0" onClick={share.dismiss}>取消分享</button>
        </div>
      )}
      {auth.status === 'signedOut' && <LoginForm adapter={adapter} />}
    </LoginFrame>
  )
}

export function AuthGate({ adapter, children }: GateProps) {
  return adapter
    ? <Session adapter={adapter}>{children}</Session>
    : <LoginFrame><LoginForm adapter={null} /></LoginFrame>
}
