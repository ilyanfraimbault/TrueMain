import type { DataDragonItem } from '#shared/utils/static-data'
import { canAppearOnTheRift, toStaticItems } from '#shared/utils/static-data'

// The site only shows ranked solo/duo games, so it serves the Rift's items alone:
// the other modes' variants are nearly half of item.json. The desktop app builds
// its own catalogue and keeps every mode.
export default defineDDragonListHandler<DataDragonItem, ReturnType<typeof toStaticItems>>(
  'item.json',
  'ddragon-rift-item-list',
  (data, version) => toStaticItems(
    Object.fromEntries(Object.entries(data).filter(([, item]) => canAppearOnTheRift(item))),
    version,
  ),
)
