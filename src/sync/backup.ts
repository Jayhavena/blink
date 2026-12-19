import type { Item } from './types'

export const maxBackupBytes = 10 * 1024 * 1024

function timestamp(value: unknown): value is number {
  return typeof value === 'number' && Number.isSafeInteger(value) && value >= 0 && value <= 8640000000000000
}

function validItem(row: Partial<Item>): row is Item {
  return typeof row.id === 'string' && !!row.id.trim()
    && typeof row.content === 'string' && !!row.content.trim()
    && !row.content.includes('\0') && !/[\uD800-\uDFFF]/u.test(row.content)
    && typeof row.isTodo === 'boolean' && typeof row.pinned === 'boolean' && typeof row.done === 'boolean'
    && timestamp(row.createdAt) && timestamp(row.updatedAt)
    && (row.deletedAt === null || timestamp(row.deletedAt))
    && (row.done ? row.isTodo && timestamp(row.doneAt) : row.doneAt === null)
}

// Older Blink exports were raw arrays. Validate the whole document before offering a preview.
export function parseBackup(text: string, owner: string): Item[] {
  if (new Blob([text]).size > maxBackupBytes) throw new Error('备份超过 10 MB，请选择较小的文件。')
  let data
  try {
    data = JSON.parse(text.replace(/^\uFEFF/, ''))
  } catch {
    throw new Error('无法解析 JSON，请检查备份是否完整。')
  }
  const rows: unknown = Array.isArray(data) ? data
    : data?.format === 'Blink' && data.version === 1 ? data.items : null
  if (!Array.isArray(rows)) throw new Error('请选择 Blink 导出的 JSON 备份。')
  const result: Item[] = []
  for (const row of rows) {
    if (!row || !validItem(row)) throw new Error('备份包含无效记录，请检查文件。')
    if (row.ownerId !== owner) throw new Error('备份与当前账号不匹配，请切换到原账号。')
    if (row.deletedAt === null) result.push({ ...row, content: row.content.trim() })
  }
  return result
}

// Repeated tasks created at different times are intentional. Copies get new IDs,
// so also compare creation time, type and text when reimporting a backup.
export function missingItems(rows: readonly Item[], existing: readonly Item[]) {
  const key = (row: Item) => JSON.stringify([row.createdAt, row.isTodo, row.content.trim()])
  const ids = new Set(existing.map(row => row.id))
  const keys = new Set(existing.map(key))
  return rows.filter(row => {
    const identity = key(row)
    const duplicate = ids.has(row.id) || keys.has(identity)
    ids.add(row.id)
    keys.add(identity)
    return !duplicate
  })
}
