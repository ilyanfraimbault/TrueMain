<script setup lang="ts">
import type { CompositionLaneReadModel } from '#shared/contract/api'
import type { ChampionStaticListItem } from '#shared/types/static-data'
import { POSITION_OPTIONS, positionLabel, type ChampionPosition } from '#shared/utils/positions'
import { championLoadingUrlFromIcon, getPositionIconUrl } from '#shared/utils/ddragon'

/**
 * The matchup page's draft, laid out like the desktop app's champion select
 * (`DraftScreen`): each team's five picks as tall cards over their lanes, the
 * role and the lane read between them. Every slot is picked the same way — a
 * click on its card opens one shared champion search.
 *
 * The role picked in the centre is the only thing that decides which two cards
 * are the matchup: the ally card on that lane is the player's own, ringed, and
 * the enemy card across is the role opponent, ringed faintly. A card's click
 * fills its own slot and never changes the role. The eight others only
 * re-weight the similarity search, while the opponent is a hard filter on the
 * sampled games.
 *
 * Purely presentational: the page owns the draft state, this component only
 * emits picks.
 */
const props = defineProps<{
  champions: ChampionStaticListItem[]
  playedPosition: ChampionPosition | null
  allySlots: Record<ChampionPosition, number | null>
  enemySlots: Record<ChampionPosition, number | null>
  /** Enables the clear button — the page decides whether anything is set. */
  hasPicks: boolean
  lane: CompositionLaneReadModel | null
  laneLoading: boolean
  /** The recommendation failed: the duel shows no figure and claims no reading. */
  laneFailed?: boolean
}>()

const emit = defineEmits<{
  'update:playedPosition': [value: ChampionPosition | null]
  'update:ally': [position: ChampionPosition, championId: number | null]
  'update:enemy': [position: ChampionPosition, championId: number | null]
  'clear': []
}>()

const championsById = useChampionsById(() => props.champions)
const championOf = (id: number | null) => (id === null ? null : championsById.value.get(id) ?? null)

const loadingArt = useCanonicalLoadingArt()
function cardChampion(id: number | null) {
  const champion = championOf(id)
  return champion ? { name: champion.name, art: loadingArt(championLoadingUrlFromIcon(champion.iconUrl)) } : null
}

const TAGS = { you: 'You', opponent: 'Opponent' } as const
const RINGS = { you: 'selected', opponent: 'opponent' } as const

type Side = 'ally' | 'enemy'

interface Card {
  position: ChampionPosition
  label: string
  championId: number | null
  mark: 'you' | 'opponent' | null
}

function cardsOf(side: Side): Card[] {
  const slots = side === 'ally' ? props.allySlots : props.enemySlots
  return POSITION_OPTIONS.map((option) => {
    const lane = option.label.toLowerCase()
    const matchup = option.value === props.playedPosition
    let label = `${side === 'ally' ? 'Ally' : 'Enemy'} ${lane}`
    if (matchup) label = side === 'ally' ? `Your champion, ${lane}` : `Role opponent, ${lane}`
    return {
      position: option.value,
      label,
      championId: slots[option.value],
      mark: matchup ? (side === 'ally' ? 'you' : 'opponent') : null,
    }
  })
}

const teams = computed(() => [
  { side: 'ally' as const, title: 'Your team', cards: cardsOf('ally') },
  { side: 'enemy' as const, title: 'Enemy team', cards: cardsOf('enemy') },
])

// ─── The champion search ───────────────────────────────────────────────────

const searchOpen = ref(false)
const target = ref<{ side: Side, card: Card } | null>(null)

const searchTitle = computed(() => {
  const card = target.value?.card
  if (!card) return ''
  if (card.mark === 'you') return 'Choose your champion'
  if (card.mark === 'opponent') return 'Choose the role opponent'
  return `Choose the ${card.label.toLowerCase()}`
})

const targetChampionId = computed(() => target.value?.card.championId ?? null)

function pickCard(side: Side, card: Card) {
  target.value = { side, card }
  searchOpen.value = true
}

function select(championId: number | null) {
  const current = target.value
  if (!current) return
  if (current.side === 'ally') emit('update:ally', current.card.position, championId)
  else emit('update:enemy', current.card.position, championId)
}
</script>

<template>
  <section
    class="grid gap-x-6 gap-y-6 lg:grid-cols-[minmax(0,1fr)_11rem_minmax(0,1fr)]"
    aria-label="Draft"
  >
    <template
      v-for="(team, index) in teams"
      :key="team.side"
    >
      <!-- The centre sits between the two teams on wide screens and between
           them in the stack on narrow ones: the grid's order puts it there. -->
      <BuilderLaneDuel
        v-if="index === 1"
        class="lg:pt-8"
        :position="playedPosition"
        :has-champion="playedPosition !== null && allySlots[playedPosition] !== null"
        :has-opponent="playedPosition !== null && enemySlots[playedPosition] !== null"
        :lane="lane"
        :loading="laneLoading"
        :failed="laneFailed"
        @update:position="$emit('update:playedPosition', $event)"
      />

      <div class="mx-auto w-full max-w-lg space-y-3 lg:max-w-none">
        <div class="flex h-5 items-center gap-2">
          <h2 class="stat-label">
            {{ team.title }}
          </h2>
          <UButton
            v-if="team.side === 'enemy' && hasPicks"
            class="ms-auto"
            variant="link"
            color="neutral"
            size="xs"
            @click="$emit('clear')"
          >
            Clear picks
          </UButton>
        </div>
        <ul class="grid grid-cols-5 gap-2">
          <li
            v-for="card in team.cards"
            :key="card.position"
            class="flex min-w-0 flex-col items-center gap-1.5"
          >
            <DraftCard
              class="aspect-[308/560]"
              :champion="cardChampion(card.championId)"
              :lane="card.position"
              :team="team.side"
              :ring="card.mark && RINGS[card.mark]"
              :aria-label="`${card.label} — ${championOf(card.championId)?.name ?? 'pick a champion'}`"
              @click="pickCard(team.side, card)"
            >
              <template v-if="card.mark">
                <span
                  v-if="championOf(card.championId)"
                  class="pointer-events-none absolute inset-0 bg-gradient-to-t from-ink-950/80 to-transparent to-35%"
                />
                <span
                  class="absolute inset-x-0 bottom-2.5 text-center text-[9px] font-semibold tracking-wider uppercase sm:text-[10px] sm:tracking-widest"
                  :class="card.mark === 'you' ? 'text-primary' : 'text-muted'"
                >{{ TAGS[card.mark] }}</span>
              </template>
            </DraftCard>
            <!-- The lane, under a placed champion — an empty card already carries it. -->
            <div class="flex h-4 items-center justify-center">
              <img v-if="card.championId !== null" :src="getPositionIconUrl(card.position)" :alt="positionLabel(card.position, { short: true })" class="size-4 opacity-70">
            </div>
          </li>
        </ul>
      </div>
    </template>

    <BuilderChampionSearch
      v-model:open="searchOpen"
      :champions="champions"
      :champion-id="targetChampionId"
      :title="searchTitle"
      @select="select"
    />
  </section>
</template>
