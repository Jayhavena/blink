// After the first approved site deployment, keep the published APK on Web-only
// rebuilds. Never read the signing environment, trust arbitrary URLs or upload.
import { createHash } from 'node:crypto'
import { mkdir, writeFile } from 'node:fs/promises'
import { join } from 'node:path'
import { argv, env } from 'node:process'
import { pathToFileURL } from 'node:url'

const base = 'https://cheerful-halva-5a1150.netlify.app/blink/android/'

async function get(file, size, request) {
  const response = await request(base + file, {
    redirect: 'error', cache: 'no-store', signal: globalThis.AbortSignal.timeout(60000),
  })
  if (response.status !== 200 || response.redirected || !response.body) throw new Error('APK channel unavailable')
  const data = new Uint8Array(size)
  let offset = 0
  for await (const chunk of response.body) {
    if (chunk.length > size - offset) throw new Error('Unexpected release size')
    data.set(chunk, offset)
    offset += chunk.length
  }
  if (offset !== size) throw new Error('Incomplete release')
  return data
}

export async function retain(pin, root, request) {
  if (pin === undefined) return // first build, before release channel activation
  const release = /^blink-v1 ([1-9]\d{0,9}) \d{1,4}\.\d{1,4}\.\d{1,4} ([1-9]\d{0,7}) ([a-f0-9]{64})$/.exec(pin)
  if (!release || Number(release[1]) > 2100000000 || Number(release[2]) > 67108864)
    throw new Error('Invalid BLINK_ANDROID_RELEASE')
  const expected = pin + '\n'
  const metadata = await get('latest.txt', expected.length, request)
  if (new globalThis.TextDecoder().decode(metadata) !== expected) throw new Error('Published version changed')
  const file = 'Blink-' + release[1] + '.apk'
  const apk = await get(file, Number(release[2]), request)
  if (createHash('sha256').update(apk).digest('hex') !== release[3]) throw new Error('APK digest mismatch')
  const output = join(root, 'blink', 'android')
  await mkdir(output, { recursive: true })
  await writeFile(join(output, file), apk, { flag: 'wx' })
  await writeFile(join(output, 'latest.txt'), metadata, { flag: 'wx' })
}

if (argv[1] && import.meta.url === pathToFileURL(argv[1]).href)
  await retain(env.BLINK_ANDROID_RELEASE, 'dist', globalThis.fetch)
