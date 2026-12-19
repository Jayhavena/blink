import { version } from '../../package.json'

export const current = { version, build: import.meta.env.VITE_BLINK_BUILD as string }
export type UpdateStatus = 'current' | 'ready' | 'offline' | 'unsupported' | 'failed'

function activated(worker: ServiceWorker) {
  return new Promise<void>((resolve, reject) => {
    const timer = window.setTimeout(() => finish(false), 20_000)
    function finish(ok: boolean) {
      window.clearTimeout(timer)
      worker.removeEventListener('statechange', changed)
      if (ok) resolve()
      else reject(new Error('Update unavailable'))
    }
    function changed() {
      if (worker.state === 'activated') finish(true)
      if (worker.state === 'redundant') finish(false)
    }
    worker.addEventListener('statechange', changed)
    changed()
  })
}

async function download() {
  const sw = navigator.serviceWorker
  const existing = await sw.getRegistration('/')
  const registration = existing ?? await sw.register('/sw.js', { scope: '/', updateViaCache: 'none' })
  if (existing && !existing.installing) await existing.update()
  const worker = registration.installing ?? registration.waiting ?? registration.active
  if (!worker) throw new Error('Missing worker')
  await activated(worker)
}

let pending: Promise<void> | undefined
function refresh() {
  if (!pending) {
    let timer: number
    const timeout = new Promise<never>((_, reject) => {
      timer = window.setTimeout(() => reject(new Error('Update timed out')), 20_000)
    })
    pending = Promise.race([download(), timeout]).finally(() => {
      window.clearTimeout(timer)
      pending = undefined
    })
  }
  return pending
}

// A new worker claims future requests. Never interrupt a draft, edit or queued write by reloading.
export function startUpdates() {
  if (!('serviceWorker' in navigator)) return
  function check() {
    if (navigator.onLine && !document.hidden) void refresh().catch(() => {})
  }
  check()
  window.addEventListener('online', check)
  document.addEventListener('visibilitychange', check)
  window.setInterval(check, 60 * 60 * 1000)
}

async function readVersion(path: string, signal: AbortSignal) {
  const response = await fetch(path, { cache: 'no-store', signal })
  if (!response.ok) throw new Error('Version unavailable')
  const data: unknown = await response.json()
  if (!data || typeof data !== 'object' || !('build' in data) || typeof data.build !== 'string'
    || !data.build || !('version' in data) || typeof data.version !== 'string') throw new Error('Invalid version')
  return data
}

export async function checkForUpdates(): Promise<UpdateStatus> {
  if (!('serviceWorker' in navigator)) return 'unsupported'
  if (!navigator.onLine) return 'offline'
  const controller = new AbortController()
  const timer = window.setTimeout(() => controller.abort(), 25_000)
  try {
    // Workbox serves the exact URL from precache. A query bypasses it to verify
    // the deployment independently, including failed installs and sign-in walls.
    const remote = await readVersion('/version.json?latest', controller.signal)
    await refresh()
    if (!navigator.serviceWorker.controller) return 'failed'
    const cached = await readVersion('/version.json', controller.signal)
    if (remote.build !== cached.build || remote.version !== cached.version) return 'failed'
    return cached.build === current.build && cached.version === current.version ? 'current' : 'ready'
  } catch {
    return navigator.onLine ? 'failed' : 'offline'
  } finally {
    window.clearTimeout(timer)
  }
}
