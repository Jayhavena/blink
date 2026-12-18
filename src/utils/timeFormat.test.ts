import { describe, expect, it } from 'vitest'
import { formatTime } from './timeFormat'

describe('formatTime', () => {
  const now = new Date(2026, 5, 8, 12).getTime()

  it.each([
    [-5_000, '刚刚'],
    [59_999, '刚刚'],
    [60_000, '1分钟前'],
    [3_599_999, '59分钟前'],
    [3_600_000, '1小时前'],
    [43_200_000, '12小时前'],
  ] as const)('formats a same-day difference of %i ms', (elapsed, expected) => {
    expect(formatTime(now - elapsed, now)).toBe(expected)
  })

  it('prioritizes local yesterday across midnight and New Year', () => {
    const midnight = new Date(2026, 0, 1).getTime()
    expect(formatTime(midnight - 1, midnight)).toBe('昨天 23:59')
    expect(formatTime(new Date(2026, 5, 7, 0, 5).getTime(), now)).toBe('昨天 00:05')
  })

  it('omits the year only within this calendar year', () => {
    expect(formatTime(new Date(2026, 0, 2, 3, 4).getTime(), now)).toBe('01-02 03:04')
    expect(formatTime(new Date(2025, 11, 31).getTime(), now)).toBe('2025-12-31')
  })
})
