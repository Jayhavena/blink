import type { AppRules } from './src/sync/schema'

// On create, data is the incoming record. On update, check both owners.
const ownsItem = 'auth.id != null && auth.id == data.ownerId'

export default {
  $default: { allow: { $default: 'false' } },
  attrs: { allow: { create: 'false', update: 'false', delete: 'false' } },
  items: {
    allow: {
      view: ownsItem,
      create: ownsItem,
      update: `${ownsItem} && auth.id == newData.ownerId`,
      delete: ownsItem,
    },
  },
} satisfies AppRules
