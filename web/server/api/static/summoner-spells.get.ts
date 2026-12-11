import type { StaticSummonerSpellData } from '#shared/types/static-data'
import { getSummonerSpellImageUrl } from '#shared/utils/ddragon'

interface DDragonSummonerSpell {
  key: string
  name: string
  image: { full: string }
  description?: string
  cooldown?: number[]
  summonerLevel?: number
}

export default defineDDragonListHandler(
  'summoner.json',
  'ddragon-summoner-list',
  (data: Record<string, DDragonSummonerSpell>, version): Record<number, StaticSummonerSpellData> => Object.fromEntries(
    Object.values(data).map(spell => [
      Number(spell.key),
      {
        id: Number(spell.key),
        name: spell.name,
        iconUrl: getSummonerSpellImageUrl(spell.image.full, version) ?? '',
        description: spell.description,
        cooldown: spell.cooldown?.[0],
        summonerLevel: spell.summonerLevel,
      } satisfies StaticSummonerSpellData,
    ]),
  ),
)
