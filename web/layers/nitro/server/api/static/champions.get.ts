import { toChampionStaticList } from '../../../../../shared/utils/static-data'
import { defineDDragonListHandler } from '../../utils/ddragon-list'

/**
 * The DDragon champion list, which both apps read and must answer identically —
 * one copy in `web/layers/nitro`. Open on the site; the admin puts it behind the
 * operator session with its own middleware
 * (`admin/server/middleware/static-session.ts`), which runs before this handler.
 */
export default defineDDragonListHandler('champion.json', 'ddragon-champion-list', toChampionStaticList)
