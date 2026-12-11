import type { StaticItemData } from '#shared/types/static-data'
import { ddragonImageUrl } from '#shared/utils/ddragon'

interface DDragonItem {
  name: string
  image: { full: string }
  gold?: { total?: number, purchasable?: boolean }
  inStore?: boolean
  plaintext?: string
  description?: string
  tags?: string[]
}

export default defineDDragonListHandler(
  'item.json',
  'ddragon-item-list',
  (data: Record<string, DDragonItem>, version): Record<number, StaticItemData> => Object.fromEntries(
    Object.entries(data).map(([id, item]) => [
      Number(id),
      {
        id: Number(id),
        name: item.name,
        iconUrl: ddragonImageUrl(version, 'item', item.image.full),
        totalGold: item.gold?.total ?? 0,
        purchasable: item.gold?.purchasable,
        inStore: item.inStore,
        plaintext: item.plaintext,
        description: item.description,
        tags: item.tags,
      } satisfies StaticItemData,
    ]),
  ),
)
