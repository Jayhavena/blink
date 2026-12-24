import assert from 'node:assert/strict'
import { createHash } from 'node:crypto'
import { mkdtemp, readFile, rm } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { join } from 'node:path'
import { test } from 'node:test'
import { retain } from '../retain-release.mjs'

const bytes = new Uint8Array([1, 2, 3])
const digest = createHash('sha256').update(bytes).digest('hex')
const pin = 'blink-v1 4 1.2.0 3 ' + digest
const metadata = pin + '\n'
const root = 'https://cheerful-halva-5a1150.netlify.app/blink/android/'

test('before first release no request; malformed pins rejected without network', async () => {
  const forbidden = () => assert.fail('unexpected network')
  await retain(undefined, '', forbidden)
  for (const bad of ['', 'https://example.invalid/', pin.replace(' 3 ', ' 99999999 ')]) {
    await assert.rejects(retain(bad, '', forbidden), /Invalid BLINK_ANDROID_RELEASE/)
  }
})

test('a web build carries only the approved artifacts; bad downloads stop the build', async t => {
  const out = await mkdtemp(join(tmpdir(), 'blink-web-'))
  t.after(() => rm(out, { recursive: true, force: true }))
  const request = (record, data, status = 200) => async (url, options) => {
    assert.equal(options.redirect, 'error')
    if (url === root + 'latest.txt') return new globalThis.Response(record)
    assert.equal(url, root + 'Blink-4.apk')
    return new globalThis.Response(data, { status })
  }
  await assert.rejects(retain(pin, out, request(metadata.replace('1.2.0', '1.2.1'), bytes)), /changed/)
  await assert.rejects(retain(pin, out, request(metadata, bytes, 302)), /unavailable/)
  await assert.rejects(retain(pin, out, request(metadata, bytes, 404)), /unavailable/)
  await assert.rejects(retain(pin, out, request(metadata, bytes.subarray(1))), /Incomplete/)
  await assert.rejects(retain(pin, out, request(metadata, 'bad')), /digest mismatch/)
  await assert.rejects(retain(pin, out, request(metadata, 'long')), /size/)
  await retain(pin, out, request(metadata, bytes))
  assert.equal(await readFile(join(out, 'blink/android/latest.txt'), 'utf8'), metadata)
  assert.deepEqual(new Uint8Array(await readFile(join(out, 'blink/android/Blink-4.apk'))), bytes)
})
