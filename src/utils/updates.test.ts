import { afterEach, expect, it, vi } from 'vitest'
import { checkForUpdates, current } from './updates'

afterEach(() => {
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

function setup() {
  const worker = Object.assign(new EventTarget(), { state: 'activated' })
  const update = vi.fn(async () => {})
  const registration = { active: worker, update }
  const serviceWorker = { getRegistration: async () => registration, controller: worker }
  const fetch = vi.fn(async () => Response.json(current))
  vi.stubGlobal('navigator', { onLine: true, serviceWorker })
  vi.stubGlobal('window', globalThis)
  vi.stubGlobal('fetch', fetch)
  return { worker, update, fetch }
}

it('waits for activation and confirms the deployed build is cached before reporting success', async () => {
  const { worker, fetch, update } = setup()
  expect(await checkForUpdates()).toBe('current')
  const newer = { ...current, build: '2027-01-01T00:00:00Z' }
  fetch.mockResolvedValueOnce(Response.json(newer))
  expect(await checkForUpdates()).toBe('failed')
  fetch.mockImplementation(async () => Response.json(newer))
  worker.state = 'installing'
  const result = checkForUpdates()
  await vi.waitFor(() => expect(update).toHaveBeenCalledTimes(3))
  expect(fetch).toHaveBeenCalledTimes(5)
  worker.state = 'activated'
  worker.dispatchEvent(new Event('statechange'))
  expect(await result).toBe('ready')
})

it('does not mistake a protected page or failed worker for a successful update', async () => {
  const { fetch, worker } = setup()
  fetch.mockResolvedValueOnce(new Response('<html>Sign in</html>'))
  expect(await checkForUpdates()).toBe('failed')
  worker.state = 'redundant'
  expect(await checkForUpdates()).toBe('failed')
})

it('does not send version requests offline or without a worker API', async () => {
  const { fetch } = setup()
  vi.stubGlobal('navigator', { serviceWorker: {}, onLine: false })
  expect(await checkForUpdates()).toBe('offline')
  vi.stubGlobal('navigator', { onLine: true })
  expect(await checkForUpdates()).toBe('unsupported')
  expect(fetch).not.toHaveBeenCalled()
})

it('allows a retry after an unresponsive update', async () => {
  vi.useFakeTimers()
  const { update } = setup()
  update.mockImplementationOnce(() => new Promise(() => {}))
  const result = checkForUpdates()
  await vi.advanceTimersByTimeAsync(26_000)
  expect(await result).toBe('failed')
  expect(await checkForUpdates()).toBe('current')
})
