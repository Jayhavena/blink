import { init } from '@instantdb/react'
import schema from './schema'

export function createClient(appId: string) {
  return init({ appId, schema, devtool: false })
}

export type Client = ReturnType<typeof createClient>
