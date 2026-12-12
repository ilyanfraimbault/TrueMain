// Dev API mock — Deterministic PRNG, the live patch and the champion seeds every fixture derives from.
// Mounted through `server/dev/api-mock.ts`; see its header.

// ─── Deterministic PRNG ──────────────────────────────────────────────────────
// mulberry32 — every payload derives from stable seeds so repeated fetches
// (and the SSR/client pair) always see identical data.

export function mulberry32(seed: number): () => number {
  let a = seed >>> 0
  return () => {
    a += 0x6D2B79F5
    let t = a
    t = Math.imul(t ^ (t >>> 15), t | 1)
    t ^= t + Math.imul(t ^ (t >>> 7), t | 61)
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296
  }
}

export const round3 = (value: number) => Math.round(value * 1000) / 1000

// ─── Live patch (memoized) ───────────────────────────────────────────────────
// The champions page pins its static-data fetches (items, rune tree) to the
// list's `patchVersion`, so the mock must advertise the real current patch or
// icons would resolve against a stale/unknown CDragon tree.

let patchPromise: Promise<string> | null = null

export function latestShortPatch(): Promise<string> {
  patchPromise ??= $fetch<string[]>('https://ddragon.leagueoflegends.com/api/versions.json')
    .then((versions) => {
      const [latest] = versions
      if (!latest) return '15.1'
      const [major, minor] = latest.split('.')
      return `${major}.${minor}`
    })
    .catch(() => '15.1')
  return patchPromise
}

/** Previous short patches for the trend chart, newest last. */
export function trendPatches(latest: string, count: number): string[] {
  const [major = 15, minor = 1] = latest.split('.').map(Number)
  const patches: string[] = []
  for (let i = count - 1; i >= 0; i--) {
    // Walk minor versions backwards, wrapping into the previous season at .1.
    const m = minor - i
    patches.push(m >= 1 ? `${major}.${m}` : `${major - 1}.${24 + m}`)
  }
  return patches
}

// ─── Archetypes: shared item/spell/skill templates ───────────────────────────

const SPELLS = { flash: 4, ignite: 14, teleport: 12, heal: 7, exhaust: 3, barrier: 21, smite: 11, ghost: 6 } as const

interface Archetype {
  starterItems: number[]
  boots: number[]
  /** Ordered completed-item pool; builds slice paths out of it. */
  items: number[]
  spells: [number, number]
  altSpells: [number, number]
  skillOrders: string[][]
}

export const ARCHETYPES = {
  marksman: {
    starterItems: [1055, 2003],
    boots: [3006, 3047],
    items: [6672, 3031, 3094, 3036, 3072, 3085, 3153, 3046],
    spells: [SPELLS.flash, SPELLS.heal],
    altSpells: [SPELLS.flash, SPELLS.barrier],
    skillOrders: [['Q', 'W', 'E'], ['Q', 'E', 'W']],
  },
  mage: {
    starterItems: [1056, 2003],
    boots: [3020, 3158],
    items: [6655, 4645, 3089, 3157, 3135, 3116, 3102, 4628],
    spells: [SPELLS.flash, SPELLS.ignite],
    altSpells: [SPELLS.flash, SPELLS.teleport],
    skillOrders: [['Q', 'W', 'E'], ['Q', 'E', 'W']],
  },
  fighter: {
    starterItems: [1054, 2003],
    boots: [3047, 3111],
    items: [3078, 3071, 3053, 6333, 3161, 3074, 3026, 3748],
    spells: [SPELLS.flash, SPELLS.teleport],
    altSpells: [SPELLS.flash, SPELLS.ignite],
    skillOrders: [['Q', 'E', 'W'], ['Q', 'W', 'E']],
  },
  assassin: {
    starterItems: [1055, 2003],
    boots: [3158, 3047],
    items: [6692, 6676, 3142, 6697, 3814, 6695, 3156, 3036],
    spells: [SPELLS.flash, SPELLS.ignite],
    altSpells: [SPELLS.flash, SPELLS.teleport],
    skillOrders: [['Q', 'W', 'E'], ['W', 'Q', 'E']],
  },
  tank: {
    starterItems: [1054, 2003],
    boots: [3047, 3111],
    items: [3068, 3065, 3075, 3110, 3083, 3742, 6665, 3084],
    spells: [SPELLS.flash, SPELLS.teleport],
    altSpells: [SPELLS.flash, SPELLS.ghost],
    skillOrders: [['Q', 'W', 'E'], ['W', 'Q', 'E']],
  },
  enchanter: {
    starterItems: [3865, 2003],
    boots: [3158, 3111],
    items: [6617, 3107, 3222, 3504, 2065, 3190, 3011, 3050],
    spells: [SPELLS.flash, SPELLS.ignite],
    altSpells: [SPELLS.flash, SPELLS.exhaust],
    skillOrders: [['E', 'Q', 'W'], ['Q', 'E', 'W']],
  },
  jungler: {
    starterItems: [1102, 2003],
    boots: [3047, 3158],
    items: [6631, 3071, 3053, 6333, 3074, 3161, 3026, 3814],
    spells: [SPELLS.flash, SPELLS.smite],
    altSpells: [SPELLS.ghost, SPELLS.smite],
    skillOrders: [['Q', 'E', 'W'], ['W', 'Q', 'E']],
  },
} satisfies Record<string, Archetype>

// Rune rows per style — real perk ids so the CDragon-backed rune tree renders
// genuine icons. [keystones, row1, row2, row3].
export const STYLE_PERKS: Record<number, [number[], number[], number[], number[]]> = {
  8000: [[8005, 8008, 8010, 8021], [9111, 8009, 9101], [9104, 9105, 9103], [8014, 8017, 8299]],
  8100: [[8112, 8128, 9923], [8126, 8139, 8143], [8136, 8120, 8138], [8135, 8105, 8106]],
  8200: [[8214, 8229, 8230], [8226, 8275, 8224], [8210, 8234, 8233], [8237, 8232, 8236]],
  8300: [[8351, 8360, 8369], [8306, 8304, 8321], [8313, 8352, 8345], [8347, 8410, 8316]],
  8400: [[8437, 8439, 8465], [8446, 8463, 8401], [8429, 8444, 8473], [8451, 8453, 8242]],
}

export const STAT_SHARDS = { offense: [5008, 5005, 5007], flex: [5008, 5010, 5001], defense: [5011, 5013, 5001] } as const

// ─── Champion seeds — one row per (champion, position) ──────────────────────

export interface ChampionSeed {
  id: number
  position: string
  archetype: keyof typeof ARCHETYPES
  keystone: number
  primaryStyle: number
  secondaryStyle: number
  /** Base win rate (0..1) the generators wobble around. */
  wr: number
  /** Lane pick rate (0..1). */
  pr: number
}

export const seed = (
  id: number,
  position: string,
  archetype: keyof typeof ARCHETYPES,
  keystone: number,
  primaryStyle: number,
  secondaryStyle: number,
  wr: number,
  pr: number,
): ChampionSeed => ({ id, position, archetype, keystone, primaryStyle, secondaryStyle, wr, pr })

export const CHAMPION_SEEDS: ChampionSeed[] = [
  // TOP
  seed(266, 'TOP', 'fighter', 8010, 8000, 8400, 0.512, 0.081),
  seed(122, 'TOP', 'fighter', 8010, 8000, 8400, 0.523, 0.094),
  seed(114, 'TOP', 'fighter', 8010, 8000, 8100, 0.507, 0.066),
  seed(86, 'TOP', 'fighter', 8010, 8000, 8400, 0.531, 0.087),
  seed(24, 'TOP', 'fighter', 8010, 8000, 8300, 0.516, 0.052),
  seed(39, 'TOP', 'fighter', 8010, 8000, 8400, 0.478, 0.049),
  seed(54, 'TOP', 'tank', 8437, 8400, 8300, 0.527, 0.043),
  seed(516, 'TOP', 'tank', 8437, 8400, 8300, 0.503, 0.038),
  seed(875, 'TOP', 'fighter', 8010, 8000, 8400, 0.519, 0.072),
  seed(17, 'TOP', 'mage', 8128, 8100, 8200, 0.495, 0.041),
  seed(92, 'TOP', 'fighter', 8010, 8000, 8100, 0.487, 0.058),
  seed(887, 'TOP', 'fighter', 8010, 8000, 8200, 0.492, 0.034),
  seed(23, 'TOP', 'fighter', 8008, 8000, 8200, 0.509, 0.029),
  seed(106, 'TOP', 'fighter', 8230, 8200, 8400, 0.514, 0.031),
  // JUNGLE
  seed(64, 'JUNGLE', 'jungler', 8010, 8000, 8100, 0.489, 0.083),
  seed(104, 'JUNGLE', 'jungler', 8008, 8000, 8100, 0.506, 0.061),
  seed(121, 'JUNGLE', 'assassin', 8112, 8100, 8000, 0.521, 0.057),
  seed(245, 'JUNGLE', 'assassin', 8128, 8100, 8200, 0.502, 0.049),
  seed(11, 'JUNGLE', 'jungler', 8008, 8000, 8100, 0.528, 0.062),
  seed(234, 'JUNGLE', 'jungler', 8010, 8000, 8100, 0.497, 0.078),
  seed(233, 'JUNGLE', 'jungler', 8010, 8000, 8100, 0.533, 0.036),
  seed(120, 'JUNGLE', 'jungler', 8230, 8200, 8000, 0.518, 0.033),
  seed(32, 'JUNGLE', 'tank', 8439, 8400, 8300, 0.536, 0.042),
  seed(154, 'JUNGLE', 'tank', 8439, 8400, 8300, 0.524, 0.038),
  seed(113, 'JUNGLE', 'tank', 8439, 8400, 8300, 0.508, 0.027),
  seed(76, 'JUNGLE', 'mage', 8112, 8100, 8200, 0.481, 0.024),
  seed(56, 'JUNGLE', 'jungler', 8128, 8100, 8000, 0.526, 0.045),
  seed(59, 'JUNGLE', 'jungler', 8010, 8000, 8300, 0.493, 0.031),
  // MIDDLE
  seed(103, 'MIDDLE', 'mage', 8112, 8100, 8200, 0.522, 0.089),
  seed(134, 'MIDDLE', 'mage', 8112, 8100, 8300, 0.517, 0.064),
  seed(157, 'MIDDLE', 'fighter', 8008, 8000, 8100, 0.484, 0.096),
  seed(777, 'MIDDLE', 'fighter', 8008, 8000, 8100, 0.498, 0.088),
  seed(238, 'MIDDLE', 'assassin', 8112, 8100, 8200, 0.503, 0.074),
  seed(91, 'MIDDLE', 'assassin', 8112, 8100, 8000, 0.515, 0.043),
  seed(517, 'MIDDLE', 'fighter', 8010, 8000, 8100, 0.491, 0.052),
  seed(268, 'MIDDLE', 'mage', 8229, 8200, 8000, 0.476, 0.037),
  seed(13, 'MIDDLE', 'mage', 8230, 8200, 8300, 0.482, 0.028),
  seed(4, 'MIDDLE', 'mage', 8360, 8300, 8200, 0.511, 0.033),
  seed(8, 'MIDDLE', 'mage', 8230, 8200, 8100, 0.520, 0.031),
  seed(112, 'MIDDLE', 'mage', 8229, 8200, 8300, 0.513, 0.041),
  seed(84, 'MIDDLE', 'assassin', 8112, 8100, 8200, 0.479, 0.061),
  seed(101, 'MIDDLE', 'mage', 8229, 8200, 8300, 0.509, 0.026),
  // BOTTOM
  seed(222, 'BOTTOM', 'marksman', 8008, 8000, 8100, 0.525, 0.104),
  seed(145, 'BOTTOM', 'marksman', 8008, 8000, 8100, 0.501, 0.112),
  seed(202, 'BOTTOM', 'marksman', 8369, 8300, 8100, 0.519, 0.083),
  seed(51, 'BOTTOM', 'marksman', 8008, 8000, 8300, 0.507, 0.078),
  seed(81, 'BOTTOM', 'marksman', 8369, 8300, 8200, 0.488, 0.091),
  seed(119, 'BOTTOM', 'marksman', 8008, 8000, 8100, 0.522, 0.039),
  seed(67, 'BOTTOM', 'marksman', 8008, 8000, 8200, 0.512, 0.057),
  seed(22, 'BOTTOM', 'marksman', 8008, 8000, 8200, 0.516, 0.048),
  seed(360, 'BOTTOM', 'marksman', 8010, 8000, 8100, 0.495, 0.044),
  seed(29, 'BOTTOM', 'marksman', 8008, 8000, 8100, 0.529, 0.036),
  seed(236, 'BOTTOM', 'marksman', 8005, 8000, 8100, 0.499, 0.053),
  seed(18, 'BOTTOM', 'marksman', 8008, 8000, 8300, 0.508, 0.042),
  // UTILITY
  seed(412, 'UTILITY', 'enchanter', 8439, 8400, 8300, 0.497, 0.086),
  seed(89, 'UTILITY', 'tank', 8439, 8400, 8300, 0.518, 0.071),
  seed(111, 'UTILITY', 'tank', 8439, 8400, 8100, 0.511, 0.064),
  seed(117, 'UTILITY', 'enchanter', 8214, 8200, 8300, 0.524, 0.058),
  seed(16, 'UTILITY', 'enchanter', 8214, 8200, 8400, 0.531, 0.043),
  seed(25, 'UTILITY', 'enchanter', 8214, 8200, 8300, 0.506, 0.049),
  seed(53, 'UTILITY', 'tank', 8439, 8400, 8300, 0.514, 0.047),
  seed(555, 'UTILITY', 'assassin', 9923, 8100, 8300, 0.492, 0.053),
  seed(235, 'UTILITY', 'marksman', 8369, 8300, 8200, 0.503, 0.046),
  seed(43, 'UTILITY', 'enchanter', 8214, 8200, 8300, 0.509, 0.039),
  seed(497, 'UTILITY', 'enchanter', 8465, 8400, 8300, 0.512, 0.044),
  seed(432, 'UTILITY', 'enchanter', 8465, 8400, 8300, 0.521, 0.032),
]

export const seedsById = new Map<number, ChampionSeed>()
for (const s of CHAMPION_SEEDS) if (!seedsById.has(s.id)) seedsById.set(s.id, s)
