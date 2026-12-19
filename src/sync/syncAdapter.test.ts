import type { SupabaseClient } from '@supabase/supabase-js'
import { expect, it, vi } from 'vitest'
import { exchange } from './replica'
import { createSyncAdapter, fromConfig } from './syncAdapter'
import type { Snapshot } from './outbox'

const local: Snapshot = {
  rows: [], revision: 10, queue: [
    { request: 'first', ids: ['item'], patch: { pinned: true, updatedAt: 3 } },
    { request: 'second', ids: ['item'], patch: { pinned: false, updatedAt: 4 } },
  ],
}

function backend() {
  const query = {
    select: vi.fn().mockReturnThis(), eq: vi.fn().mockReturnThis(),
    gt: vi.fn().mockReturnThis(), order: vi.fn().mockReturnThis(),
    limit: vi.fn().mockResolvedValue({ data: [] }),
  }
  const rpc = vi.fn().mockResolvedValue({ error: null })
  const db = { from: () => query, rpc } as unknown as SupabaseClient
  return { db, query, rpc }
}

it('retries a partially sent queue with the original operation IDs and owner', async () => {
  const { db, rpc, query } = backend()
  rpc.mockResolvedValueOnce({}).mockResolvedValueOnce({ error: new Error('offline') })
  await expect(exchange(db, 'a', local)).rejects.toThrow('offline')
  expect(query.select).not.toHaveBeenCalled()
  const result = await exchange(db, 'a', local)
  expect(rpc.mock.calls.map(([, args]) => args.p_request)).toEqual(['first', 'second', 'first', 'second'])
  expect(rpc).toHaveBeenCalledWith('blink_apply', expect.objectContaining({ p_owner: 'a' }))
  expect(result.acknowledged).toEqual(new Set(['first', 'second']))
  expect(query.eq).toHaveBeenCalledWith('ownerId', 'a')
  expect(query.gt).toHaveBeenCalledWith('revision', 10)
})

it('pages by server revision and rejects mixed accounts and invalid cursors', async () => {
  const { db, query } = backend()
  const page = Array.from({ length: 500 }, (_, i) => ({ ownerId: 'a', revision: 11 + i }))
  query.limit.mockResolvedValueOnce({ data: page })
  expect((await exchange(db, 'a', local)).rows).toHaveLength(500)
  expect(query.gt).toHaveBeenLastCalledWith('revision', 510)
  for (const row of [{ ownerId: 'b', revision: 11 }, { ownerId: 'a', revision: 9 }]) {
    query.limit.mockResolvedValueOnce({ data: [row] })
    await expect(exchange(db, 'a', local)).rejects.toThrow()
  }
})

it('keeps email OTP leading zeros, rejects redirects and signs out this device only', async () => {
  vi.stubGlobal('navigator', { onLine: true })
  try {
    const auth = {
      onAuthStateChange: vi.fn(), signInWithOtp: vi.fn().mockResolvedValue({}),
      verifyOtp: vi.fn().mockResolvedValue({ data: { session: {} } }),
      signOut: vi.fn().mockResolvedValue({}),
    }
    const adapter = createSyncAdapter({ auth } as unknown as SupabaseClient, 'test', 'key')
    const email = 'user@example.invalid'
    await adapter.sendMagicCode(' ' + email)
    expect(auth.signInWithOtp).toHaveBeenCalledWith({ email })
    await expect(adapter.verifyMagicCode(email, '12345a')).rejects.toThrow()
    expect(auth.verifyOtp).not.toHaveBeenCalled()
    await adapter.verifyMagicCode(email, '012345')
    expect(auth.verifyOtp).toHaveBeenCalledWith({ email, token: '012345', type: 'email' })
    await adapter.signOut()
    expect(auth.signOut).toHaveBeenCalledWith({ scope: 'local' })
  } finally {
    vi.unstubAllGlobals()
  }
})

it('refuses missing settings, secret keys and unencrypted remote endpoints', () => {
  expect(fromConfig()).toBeNull()
  expect(fromConfig('https://example.invalid', 'sb_secret_fixture')).toBeNull()
  expect(fromConfig('http://example.invalid', 'sb_publishable_fixture')).toBeNull()
})

it('acknowledges only the bounded batch that actually reached the server', async () => {
  const { db, rpc } = backend()
  const queue = Array.from({ length: 35 }, (_, i) => ({ ...local.queue[0], request: String(i) }))
  const { acknowledged } = await exchange(db, 'a', { ...local, queue })
  expect(rpc).toHaveBeenCalledTimes(32)
  expect([...acknowledged]).toEqual(queue.slice(0, 32).map(change => change.request))
})
