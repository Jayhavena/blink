type DraftStorage = Pick<Storage, 'getItem' | 'setItem' | 'removeItem'>

const draftKey = (userId: string) => `blink:draft:${userId}`

export function readDraft(userId: string, storage?: DraftStorage): string {
  try {
    // Accessing localStorage itself may throw when persistence is blocked.
    return (storage ?? window.localStorage).getItem(draftKey(userId)) ?? ''
  } catch {
    return ''
  }
}

export function writeDraft(userId: string, text: string, storage?: DraftStorage): boolean {
  try {
    (storage ?? window.localStorage).setItem(draftKey(userId), text)
    return true
  } catch {
    return false
  }
}

export function clearDraft(userId: string, storage?: DraftStorage): boolean {
  try {
    (storage ?? window.localStorage).removeItem(draftKey(userId))
    return true
  } catch {
    return false
  }
}
