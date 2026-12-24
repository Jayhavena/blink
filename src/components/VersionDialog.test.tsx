import { renderToStaticMarkup } from 'react-dom/server'
import { afterEach, expect, it, vi } from 'vitest'
import { VersionDialog } from './VersionDialog'

afterEach(() => vi.unstubAllGlobals())
function dialog(userAgent: string) {
  vi.stubGlobal('navigator', { userAgent })
  return renderToStaticMarkup(<VersionDialog onClose={vi.fn()} />)
}

it('keeps the web action available without offering APK installation in browsers', () => {
  const html = dialog('Mozilla/5.0 (Linux; Android 15)')
  expect(html).toContain('检查网页更新')
  expect(html).not.toMatch(/check-apk|安装包更新|覆盖安装/)
})

it('explains the one-time bootstrap on old Blink shells', () => {
  const html = dialog('Android; wv) BlinkAndroid/1.1.0')
  expect(html).toContain('手动覆盖安装一次')
  expect(html).toContain('检查网页更新')
  expect(html).not.toContain('check-apk')
})

it('offers only the fixed native check on a capable shell', () => {
  const html = dialog('Android; wv) BlinkAndroid/1.2.0 BlinkApkUpdate/1')
  expect(html).toContain('检查网页更新')
  expect(html).toContain('href="/__blink/check-apk"')
  expect(html).toContain('检查 Android 安装包更新')
  expect(html).not.toContain('手动覆盖安装一次')
})
