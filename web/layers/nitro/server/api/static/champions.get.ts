import type { ChampionStaticListItem } from '../../../../../shared/types/static-data'
import { ddragonImageUrl, isLiveChampionId } from '../../../../../shared/utils/ddragon'
import { defineDDragonListHandler } from '../../utils/ddragon-list'

/**
 * The DDragon champion list, which both apps read and must answer identically —
 * one copy in `web/layers/nitro` (#1625; the two copies it replaced had drifted,
 * #1226). Open on the site; the admin puts it behind the operator session with
 * its own middleware (`admin/server/middleware/static-session.ts`), which runs
 * before this handler.
 */
export default defineDDragonListHandler(
  'champion.json',
  'ddragon-champion-list',
  (data: Record<string, { id: string, key: string, name: string, image: { full: string } }>, version): ChampionStaticListItem[] =>
    Object.values(data)
      .map(champ => ({
        championId: Number(champ.key),
        name: champ.name,
        iconUrl: ddragonImageUrl(version, 'champion', champ.image.full),
      }))
      .filter(item => isLiveChampionId(item.championId)),
)
