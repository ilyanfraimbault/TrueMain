// Dev API mock — Item context: the situations each archetype's build verdicts carry.
// Mounted through `server/dev/api-mock.ts`; see its header.

import { ARCHETYPES, mulberry32, round3, seedsById } from './seeds'

type MockSituation = [axis: string, bucket: 'High' | 'Low']

/**
 * The situations each archetype's mocked verdicts carry: the second and third build items,
 * then the two boots — an empty list is a `Preference`. Chosen per item the way the fold
 * would allow them (`ItemContextWhitelist.For` and `Answers`, #2256): the axis has to be one
 * the item's stats answer, at the end they answer it. A fixture that hung "against heavy crowd
 * control" on Rapid Firecannon made the preview show exactly the nonsense the rule exists to
 * prevent.
 */
const MOCK_SITUATIONS: Record<keyof typeof ARCHETYPES, [MockSituation[], MockSituation[], MockSituation[], MockSituation[]]> = {
  marksman: [
    [['AllyMagicDamage', 'High']],
    [['AllyMagicDamage', 'High'], ['OwnGoldLeadAt15', 'Low']],
    [],
    [['EnemyPhysicalDamage', 'High']],
  ],
  mage: [
    [['EnemyFrontline', 'High']],
    [['AllyMagicDamage', 'Low'], ['OwnGoldLeadAt15', 'High']],
    [['EnemyFrontline', 'High']],
    [],
  ],
  fighter: [
    [['EnemyFrontline', 'High']],
    [['AllyMagicDamage', 'High'], ['OwnGoldLeadAt15', 'Low']],
    [['EnemyPhysicalDamage', 'High']],
    [['EnemyCrowdControl', 'High']],
  ],
  assassin: [
    [['AllyMagicDamage', 'High']],
    [['AllyMagicDamage', 'High'], ['OwnGoldLeadAt15', 'High']],
    [],
    [['EnemyPhysicalDamage', 'High']],
  ],
  tank: [
    [['EnemyMagicDamage', 'High']],
    [['EnemySustain', 'High'], ['EnemyCrit', 'High']],
    [['EnemyPhysicalDamage', 'High']],
    [['EnemyCrowdControl', 'High']],
  ],
  enchanter: [
    [['OwnGoldLeadAt15', 'Low']],
    [['OwnGoldLeadAt15', 'High']],
    [],
    [['EnemyCrowdControl', 'High']],
  ],
  jungler: [
    [['EnemyFrontline', 'High']],
    [['AllyMagicDamage', 'High'], ['OwnGoldLeadAt15', 'Low']],
    [['EnemyPhysicalDamage', 'High']],
    [],
  ],
}

/**
 * Situational build context (#1451): one verdict of each class, so the hover card can be
 * eyeballed in every state without a backend — core (no lines), situational with one axis,
 * situational with two, and a preference. The item ids are pulled from the same archetype
 * `mockChampionDetail` builds its tree, boots and starter rows from, so the cards attach to
 * what is actually on screen instead of to ids nothing renders; their situations come from
 * `MOCK_SITUATIONS`.
 */
export function mockItemContext(championId: number, position: string | undefined) {
  const s = seedsById.get(championId)
  if (!s) return null

  const archetype = ARCHETYPES[s.archetype]
  const rng = mulberry32(championId * 17 + (position?.length ?? 0))
  const branchGames = 400 + Math.floor(rng() * 2000)

  const axis = (
    name: string,
    bucket: 'High' | 'Low',
    rateIn: number,
    rateOut: number,
    draftTime = true,
  ) => {
    const half = Math.round(branchGames / 2)
    return {
      axis: name,
      bucket,
      draftTime,
      gamesIn: Math.round(rateIn * half),
      totalIn: half,
      gamesOut: Math.round(rateOut * half),
      totalOut: half,
      rateIn,
      rateOut,
      lift: round3(rateIn - rateOut),
      patchWindow: 1,
    }
  }

  const item = (
    slot: 'Build' | 'Boots' | 'Starter',
    itemId: number,
    itemClass: 'Core' | 'Situational' | 'Preference',
    pickRate: number,
    axes: ReturnType<typeof axis>[],
    patchWindow = 1,
    // The branch the step was decided on (#1496) — 0 is where every build starts, and where
    // the boots and starter decisions live.
    parentItemId = 0,
  ) => ({
    slot,
    parentItemId,
    itemId,
    class: itemClass,
    games: Math.round(pickRate * branchGames),
    branchGames,
    pickRate,
    winRate: round3(0.48 + rng() * 0.08),
    patchWindow,
    axes,
  })

  const items = archetype.items
  const [second, third, firstBoots, secondBoots] = MOCK_SITUATIONS[s.archetype]
  // Rates fall from the strongest line down, as the fold orders them.
  const situational = (
    slot: 'Build' | 'Boots',
    itemId: number,
    pickRate: number,
    situations: MockSituation[],
    parentItemId = 0,
  ) => item(
    slot,
    itemId,
    situations.length ? 'Situational' : 'Preference',
    pickRate,
    situations.map(([name, bucket], index) =>
      axis(name, bucket, 0.62 - index * 0.08, 0.18 + index * 0.02, name !== 'OwnGoldLeadAt15')),
    1,
    parentItemId,
  )

  return {
    championId,
    position: position ?? s.position,
    patch: null,
    allRanks: true,
    items: [
      // The build verdicts chain, as the tree does: each step hangs off the one before it.
      item('Build', items[0]!, 'Core', 0.93, []),
      situational('Build', items[1]!, 0.42, second, items[0]!),
      situational('Build', items[2]!, 0.31, third, items[1]!),
      item('Build', items[3]!, 'Preference', 0.27, [], 1, items[1]!),
      situational('Boots', archetype.boots[0]!, 0.38, firstBoots),
      situational('Boots', archetype.boots[1]!, 0.34, secondBoots),
      // The starter is the answer to the lane, so every lane-opponent axis is open to it; the
      // gold lead at 15 is a build-slot axis only.
      item('Starter', archetype.starterItems[0]!, 'Situational', 0.52, [
        axis('OpponentRanged', 'Low', 0.66, 0.24),
      ]),
      item('Starter', archetype.starterItems[1]!, 'Situational', 0.41, [
        axis('OpponentLanePressure', 'High', 0.57, 0.22),
      ]),
    ],
  }
}
