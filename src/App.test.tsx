import { renderToStaticMarkup } from 'react-dom/server'
import { expect, it, vi } from 'vitest'
import App from './App'
import type { AuthState, SyncAdapter } from './sync/types'

const actions = {
  importBackup: vi.fn(), createItem: vi.fn(), updateContent: vi.fn(), toggleTodo: vi.fn(), toggleDone: vi.fn(),
  togglePinned: vi.fn(), softDelete: vi.fn(), clearCompleted: vi.fn(), restoreItems: vi.fn(),
}

function session(auth: AuthState): SyncAdapter {
  return {
    useAuth: () => auth,
    useItems: vi.fn(() => { throw new Error('Unexpected private query') }),
    sendMagicCode: vi.fn(),
    verifyMagicCode: vi.fn(),
    signOut: vi.fn(),
  }
}

it('keeps login disabled and explains missing configuration', () => {
  const html = renderToStaticMarkup(<App adapter={null} />)
  expect(html).toContain('VITE_SUPABASE_URL 和 VITE_SUPABASE_PUBLISHABLE_KEY')
  expect(html).toMatch(/<button[^>]*disabled/)
  expect(html).toMatch(/<svg[^>]*aria-hidden="true"/)
})

it('shows only email login before authentication', () => {
  const adapter = session({ status: 'signedOut' })
  const html = renderToStaticMarkup(<App adapter={adapter} />)
  expect(html).toMatch(/<input[^>]*type="email"/)
  expect(html).toContain('发送验证码')
  expect(html).not.toContain('退出登录')
  expect(adapter.useItems).not.toHaveBeenCalled()
})

it('never mounts private content or reveals raw authentication errors during recovery', () => {
  const loading = renderToStaticMarkup(<App adapter={session({ status: 'loading' })} />)
  expect(loading).toContain('正在读取登录状态')
  const failed = session({ status: 'error', error: new Error('internal detail') })
  const html = renderToStaticMarkup(<App adapter={failed} />)
  expect(html).toContain('重试')
  expect(html).not.toContain('internal detail')
  expect(failed.useItems).not.toHaveBeenCalled()
})

it('shows sync status and capture controls only after authentication', () => {
  const adapter = session({ status: 'signedIn', userId: 'a' })
  adapter.useItems = () => ({
    items: [], deletedItems: [], cacheStatus: 'ready', status: 'offline',
    actions, pendingCount: 0, lastSyncedAt: null, retrySync: vi.fn(),
  })
  const html = renderToStaticMarkup(<App adapter={adapter} />)
  expect(html).toContain('同步不可用')
  expect(html).toContain('快速记录')
  expect(html).toContain('更多操作')
  expect(html).not.toContain('发送验证码')
})

it.each([
  ['loading', 'syncing', '正在读取本机记录'],
  ['loading', 'offline', '正在读取本机记录'],
  ['error', 'offline', '暂时无法读取本机记录'],
  ['ready', 'syncing', '正在同步记录'],
  ['ready', 'offline', '本机暂无记录'],
  ['ready', 'synced', '写下第一条灵感或待办'],
] as const)('distinguishes %s cache and %s network on startup', (cacheStatus, status, message) => {
  const adapter = session({ status: 'signedIn', userId: 'a' })
  adapter.useItems = () => ({
    items: [], deletedItems: [], cacheStatus, status,
    actions, pendingCount: 0, lastSyncedAt: null, retrySync: vi.fn(),
  })
  const html = renderToStaticMarkup(<App adapter={adapter} />)
  expect(html).toContain(message)
  expect(html.includes('写下第一条')).toBe(status === 'synced')
})

it('presents filters as one native radio group and names the capture mode and action', () => {
  const adapter = session({ status: 'signedIn', userId: 'a' })
  adapter.useItems = () => ({
    items: [], deletedItems: [], cacheStatus: 'ready', status: 'synced',
    actions, pendingCount: 0, lastSyncedAt: null, retrySync: vi.fn(),
  })
  const html = renderToStaticMarkup(<App adapter={adapter} />)
  expect(html).toContain('role="radiogroup"')
  expect(html.match(/<input[^>]*type="radio"/g)).toHaveLength(3)
  expect(html.match(/<input[^>]*checked=""/g)).toHaveLength(1)
  expect(html).toContain('当前为灵感，切换为待办')
})

it('does not expose recently deleted text or counts in the normal workspace', () => {
  const adapter = session({ status: 'signedIn', userId: 'a' })
  adapter.useItems = () => ({
    items: [], cacheStatus: 'ready', status: 'synced',
    deletedItems: [{
      id: 'deleted', content: '只在最近删除中显示', ownerId: 'a', createdAt: 1, updatedAt: 2,
      deletedAt: 2, isTodo: false, done: false, pinned: false, doneAt: null,
    }],
    actions, pendingCount: 0, lastSyncedAt: null, retrySync: vi.fn(),
  })
  const html = renderToStaticMarkup(<App adapter={adapter} />)
  expect(html).not.toContain('只在最近删除中显示')
  expect(html).toContain('写下第一条灵感或待办')
})
