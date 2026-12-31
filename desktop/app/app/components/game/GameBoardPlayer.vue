<script setup lang="ts">
import { formatPercentage } from '#shared/utils/percentages'
import { formatKdaRatio } from '#shared/utils/kda'
import { positionLabel } from '#shared/utils/positions'
import { formatLeaguePoints, formatRank, isApexTier } from '#shared/utils/ranks'
import { winRateTone } from '#common/utils/rate-tone'
import { tierColor } from '#common/utils/tiers'
import type { PlayerForm, Read } from '~/types/loading'
import type { RankedQueue } from '~/types/record'
import type { BoardSeat } from '~/utils/game-board'
import { seatName } from '~/utils/game-board'
import { championRecord, isRanked, roleFit, seasonWinRate } from '~/utils/player-intel'

/**
 * One player's half of a board row, from the lane outwards: their latest
 * games, how they do on the champion they are on, who they are. The right-hand
 * team is drawn mirrored, so each lane reads as a face-off.
 */
const props = withDefaults(defineProps<{
  seat: BoardSeat | null
  /** The loading screen is reading the game: a line still missing is coming. */
  reading?: boolean
  clock?: number | null
  mirrored?: boolean
}>(), { reading: false, clock: null, mirrored: false })

const { nameOf } = useChampionStatics()
/** The true-main mark, from the lookup the page asked. */
const markOf = useTruemainMarkOf()

const line = computed(() => props.seat?.line ?? null)
const mark = computed(() => markOf(line.value))
const hidden = computed(() => line.value?.kind === 'hidden')
const championName = computed(() => (props.seat?.championId == null ? 'this champion' : nameOf(props.seat.championId)))
const name = computed(() => (props.seat ? seatName(props.seat, championName.value) : ''))

/**
 * Where each read stands, as the loading screen sent it. A line still missing
 * while the board reads is pending; without a line once it is done, or for a
 * hidden player, nothing is coming and nothing is drawn.
 */
const PENDING = { state: 'pending' } as const
const coming = computed(() => (line.value === null && props.reading ? PENDING : null))
const known = computed(() => (line.value?.kind === 'known' ? line.value : null))
const formRead = computed<Read<PlayerForm> | null>(() => known.value?.form ?? coming.value)
const rankRead = computed<Read<RankedQueue | null> | null>(() => known.value?.rank ?? coming.value)
const form = computed(() => (formRead.value?.state === 'ok' ? formRead.value.value : null))
const rank = computed(() => (rankRead.value?.state === 'ok' ? rankRead.value.value : null))
const ranked = computed(() => (rank.value && isRanked(rank.value) ? rank.value : null))

const rankTitle = computed(() => {
  const queue = rank.value
  if (!queue) return 'Unranked this season'
  const which = queue.queueType === 'RANKED_FLEX_SR' ? 'Ranked Flex' : 'Ranked Solo/Duo'
  const parts = [isRanked(queue) ? `${which}, ${formatLeaguePoints(queue.leaguePoints)}` : which]
  const record = seasonWinRate(queue)
  if (record !== null) parts.push(`${queue.wins}W ${queue.losses}L, ${formatPercentage(record, 0)} this season`)
  return parts.join(' · ')
})

/** Said only when the role was given to them: most players are on their own. */
const autofill = computed(() => {
  const fit = form.value ? roleFit(props.seat?.position ?? '', form.value.positions) : null
  if (fit?.kind !== 'autofill') return null
  const here = positionLabel(fit.position, { short: true }) ?? fit.position
  const games = `${fit.games} of their last ${fit.roleGames} role-assigned games in ${here}`
  const usual = positionLabel(fit.usual, { short: true })
  return usual ? `Usually ${usual} · ${games}` : games
})

const record = computed(() => (form.value ? championRecord(form.value) : null))
const recordTitle = computed(() => (record.value && form.value
  ? `${record.value.games} of their last ${form.value.games} games on ${championName.value} · ${formatKdaRatio(record.value.kda)} KDA`
  : `No game on ${championName.value} in their last ${form.value?.games ?? 0}`))
</script>

<template>
  <div v-if="seat" class="flex min-w-0 items-center gap-2" :class="mirrored && 'flex-row-reverse'">
    <GameBoardPortrait :seat="seat" :clock="clock" :mirrored="mirrored" />

    <div class="flex min-w-0 flex-1 flex-col gap-0.5" :class="mirrored && 'items-end'">
      <p class="flex max-w-full items-center gap-1.5 text-[13px]" :class="mirrored && 'flex-row-reverse'">
        <template v-if="hidden">
          <span class="truncate text-muted">Anonymous</span>
          <UIcon name="i-lucide-eye-off" class="size-3.5 shrink-0 text-dimmed" />
        </template>
        <template v-else>
          <UTooltip :text="seat.riotId || name">
            <span class="truncate font-semibold text-highlighted">{{ name }}</span>
          </UTooltip>
          <TruemainMark v-if="mark" :mark="mark" />
          <UTooltip v-if="autofill" :text="autofill">
            <span class="shrink-0 rounded-sm px-1 text-2xs font-medium text-highlighted ring-1 ring-accented">Autofill</span>
          </UTooltip>
        </template>
      </p>
      <div class="flex h-4 max-w-full items-center gap-1 whitespace-nowrap text-xs" :class="mirrored && 'flex-row-reverse'">
        <UTooltip v-if="ranked" :text="rankTitle">
          <span class="flex min-w-0 items-center gap-1" :class="mirrored && 'flex-row-reverse'">
            <RankIcon :tier="ranked.tier" :size="15" />
            <span class="truncate font-semibold" :class="tierColor(ranked.tier)">{{ formatRank(ranked.tier, ranked.division, { lp: isApexTier(ranked.tier) ? ranked.leaguePoints : null }) }}</span>
            <span v-if="ranked.queueType === 'RANKED_FLEX_SR'" class="text-2xs text-muted">Flex</span>
          </span>
        </UTooltip>
        <UTooltip v-else-if="rank" :text="rankTitle">
          <span class="text-muted">Placements</span>
        </UTooltip>
        <USkeleton v-else-if="rankRead?.state === 'pending'" class="h-3 w-20" />
        <span v-else-if="rankRead?.state === 'ok'" class="text-muted">Unranked</span>
      </div>
    </div>

    <div class="flex w-[3.25rem] shrink-0 flex-col items-center leading-tight tabular-nums">
      <UTooltip v-if="form" :text="recordTitle">
        <span v-if="record" class="flex flex-col items-center">
          <span class="text-sm font-semibold" :class="winRateTone(record.winRate)">{{ formatPercentage(record.winRate, 0) }}</span>
          <span class="whitespace-nowrap text-2xs text-muted">{{ record.games }} {{ record.games === 1 ? 'game' : 'games' }}</span>
        </span>
        <span v-else class="whitespace-nowrap text-xs font-semibold text-highlighted">First time</span>
      </UTooltip>
      <USkeleton v-else-if="formRead?.state === 'pending'" class="h-3 w-10" />
    </div>

    <!-- In game the summoner spells take their room from here. -->
    <div class="shrink-0" :class="seat.live ? 'w-36 @4xl:w-[10.5rem] @5xl:w-48' : 'w-[10.5rem] @4xl:w-48'">
      <GameRecentTiles v-if="form?.recent.length" :games="form.recent" :champion-id="seat.championId" :mirrored="mirrored" />
      <USkeleton v-else-if="formRead?.state === 'pending'" class="h-6 w-full" />
      <p v-else-if="formRead?.state === 'failed'" class="text-xs text-muted" :class="!mirrored && 'text-right'">History unavailable</p>
    </div>
  </div>

  <div v-else class="flex items-center" :class="mirrored && 'justify-end'">
    <span class="stat-label">Empty slot</span>
  </div>
</template>
