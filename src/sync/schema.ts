import { i, type InstantRules } from '@instantdb/react'

const schema = i.schema({
  entities: {
    items: i.entity({
      ownerId: i.string().indexed(),
      content: i.string(),
      isTodo: i.boolean(),
      done: i.boolean(),
      pinned: i.boolean(),
      createdAt: i.number(),
      updatedAt: i.number(),
      doneAt: i.number().optional(),
      deletedAt: i.number().optional(),
    }),
  },
})

export type AppRules = InstantRules<typeof schema>
export default schema
