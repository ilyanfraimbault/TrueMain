import type {
  ChampionStaticData,
  RuneTreeResponse,
  StaticItemData,
  StaticSummonerSpellData,
} from '#shared/types/static-data'
import { communityDragonPatch } from '#shared/utils/static-data'
import { ddragonChampionStatic, ddragonItems, ddragonSummoners, runeTreeOf } from '~/utils/data-dragon'

/**
 * Items, summoner spells, the rune tree and champion spells, in the shapes the
 * site's static endpoints return — what the twinned tooltip and core-view
 * components take as props, from the app's one Data Dragon loader
 * (`utils/data-dragon.ts`): read once per patch and held for the session; a
 * champion's spells the first time it is asked for.
 *
 * `pending` flags mirror the site's: while a map is in flight its icons show a
 * loading box, and once it settles a still-missing icon is final.
 */
export function useStaticData() {
  const { patch } = useChampionStatics()

  const items = useState<Record<number, StaticItemData>>('static-items', () => ({}))
  const summoners = useState<Record<number, StaticSummonerSpellData>>('static-summoners', () => ({}))
  const runeTree = useState<RuneTreeResponse | null>('static-rune-tree', () => null)
  const champions = useState<Record<number, ChampionStaticData>>('static-champions', () => ({}))
  const loadedFor = useState<string>('static-patch', () => '')
  const pending = useState<boolean>('static-pending', () => true)

  async function load(version: string) {
    if (!version || loadedFor.value === version) return
    loadedFor.value = version
    pending.value = true
    const [itemData, summonerData, tree] = await Promise.allSettled([
      ddragonItems(version),
      ddragonSummoners(version),
      runeTreeOf(communityDragonPatch(version)),
    ])
    if (itemData.status === 'fulfilled') items.value = itemData.value
    if (summonerData.status === 'fulfilled') summoners.value = summonerData.value
    if (tree.status === 'fulfilled') runeTree.value = tree.value
    // Offline: let the next patch read try again rather than keep empty maps.
    if ([itemData, summonerData, tree].some(result => result.status === 'rejected')) loadedFor.value = ''
    pending.value = false
  }

  watch(patch, load, { immediate: true })

  /** One champion's Q/W/E/R, fetched the first time it is asked for. */
  async function loadChampion(championId: number) {
    const version = patch.value
    if (!version || champions.value[championId]) return
    try {
      const detail = await ddragonChampionStatic(version, championId)
      if (detail) champions.value = { ...champions.value, [championId]: detail }
    }
    catch {
      // The skill order falls back to its Q/W/E labels.
    }
  }

  const championStatic = (championId: number): ChampionStaticData | null => champions.value[championId] ?? null

  return { items, summoners, runeTree, pending, loadChampion, championStatic }
}
