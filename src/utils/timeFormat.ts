const pad = (value: number) => String(value).padStart(2, '0')

export function formatTime(timestamp: number, now = Date.now()): string {
  const date = new Date(timestamp)
  const today = new Date(now)
  const minutes = Math.floor((now - timestamp) / 60_000)
  if (minutes < 0) return '刚刚'

  // Compare local calendar days, including short/long days at DST boundaries.
  today.setHours(0, 0, 0, 0)
  if (date >= today) {
    if (minutes < 1) return '刚刚'
    if (minutes < 60) return `${minutes}分钟前`
    return `${Math.floor(minutes / 60)}小时前`
  }

  const clock = `${pad(date.getHours())}:${pad(date.getMinutes())}`
  const yesterday = new Date(today)
  yesterday.setDate(today.getDate() - 1)
  if (date >= yesterday) return `昨天 ${clock}`

  const day = `${pad(date.getMonth() + 1)}-${pad(date.getDate())}`
  return date.getFullYear() === today.getFullYear()
    ? `${day} ${clock}`
    : `${date.getFullYear()}-${day}`
}
