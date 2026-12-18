<script setup lang="ts">
import { getPositionIconUrl } from '#shared/utils/ddragon'
import { formatPercentage } from '#shared/utils/percentages'
import { formatKdaRatio } from '#shared/utils/kda'
import { splitRiotId } from '#shared/utils/riot-id'
import { isChampionPosition, positionLabel } from '#shared/utils/positions'
import type { LoadingPlayer, PlayerForm, Read } from '~/types/loading'
import type { RankedQueue } from '~/types/record'
import { formatLeaguePoints, formatRank } from '#shared/utils/ranks'
import { winRateTone } from '#common/utils/rate-tone'
import { tierColor } from '#common/utils/tiers'
import {
  GOOD_KDA,
  championRecord,
  isRanked,
  recentWinRate,
  roleFit,
  seasonWinRate,
  streakOf,
} from '~/utils/player-intel'

/**
 * What the Game page says about one player, in place of the items and
 * K/D/A the game already shows: their standing, whether they are on their
 * role or autofilled, how they do on the champion they are on, their streak
 * and their latest games — all read through the player's own client by the
 * loading screen (`useLoadingPlayers`). Drawn mirrored for the right-hand
 * team, so each lane reads as a face-off.
 */
const props = withDefaults(defineProps<{
  riotId: string
  /** The role played in this game, as the game names it. */
  position: string
  championId: number | null
  /** The loading screen's line for this player; null when it has none. */
  line: LoadingPlayer | null
  /** The loading screen's status is `reading`: a line still missing is coming. */
  reading: boolean
  mirrored?: boolean
}>(), { mirrored: false })

const { nameOf } = useChampionStatics()
/** The true-main mark, from the lookup the page asked. */
const markOf = useTruemainMarkOf()
const mark = computed(() => markOf(props.line))

const identity = computed(() => splitRiotId(props.riotId))

const known = computed(() => (props.line?.kind === 'known' ? props.line : null))
const hidden = computed(() => props.line?.kind === 'hidden')
/**
 * Where each read stands, as the loading screen sent it: a line still missing
 * while the board reads is pending; without a line once it is done, or for a
 * hidden player, nothing is coming and nothing is drawn.
 */
const PENDING = { state: 'pending' } as const
const coming = computed(() => props.line === null && props.reading)
const formRead = computed<Read<PlayerForm> | null>(() => known.value?.form ?? (coming.value ? PENDING : null))
const rankRead = computed<Read<RankedQueue | null> | null>(() => known.value?.rank ?? (coming.value ? PENDING : null))
const form = computed(() => (formRead.value?.state === 'ok' ? formRead.value.value : null))

// ─── Rank ───────────────────────────────────────────────────────────────────

const rank = computed(() => (rankRead.value?.state === 'ok' ? rankRead.value.value : null))
const ranked = computed(() => (rank.value && isRanked(rank.value) ? rank.value : null))
const rankTitle = computed(() => {
  const queue = rank.value
  if (!queue) return 'Unranked this season'
  const record = seasonWinRate(queue)
  const which = queue.queueType === 'RANKED_FLEX_SR' ? 'Ranked Flex' : 'Ranked Solo/Duo'
  return record === null ? which : `${which} · ${queue.wins}W ${queue.losses}L · ${formatPercentage(record, 0)} this season`
})

// ─── Role, champion, streak ─────────────────────────────────────────────────

const lane = (position: string | null) => (position && isChampionPosition(position) ? position : null)
const fit = computed(() => {
  const position = props.position || props.line?.position || ''
  return form.value ? roleFit(position, form.value.positions) : null
})
const fitTitle = computed(() => {
  const value = fit.value
  if (!value) return ''
  const here = positionLabel(value.position, { short: true }) ?? value.position
  const games = `${value.games} of their last ${value.roleGames} role-assigned games in ${here}`
  if (value.kind === 'main') return `Plays ${here} most · ${games}`
  const usual = lane(value.usual)
  return usual ? `Usually ${positionLabel(usual, { short: true })} · ${games}` : games
})

const champion = computed(() => (form.value ? championRecord(form.value) : null))
const championName = computed(() => (props.championId === null ? 'this champion' : nameOf(props.championId)))
const championTitle = computed(() => {
  const record = champion.value
  if (!form.value) return ''
  if (!record) return `No game on ${championName.value} in their last ${form.value.games}`
  const line = `${record.kills.toFixed(1)} / ${record.deaths.toFixed(1)} / ${record.assists.toFixed(1)} on average`
  return `${record.games} of their last ${form.value.games} games on ${championName.value} · ${line}`
})

const streak = computed(() => (form.value ? streakOf(form.value) : null))
const recentRate = computed(() => (form.value ? recentWinRate(form.value) : null))
</script>

<template>
  <div class="flex min-w-0 flex-1 items-center gap-3" :class="mirrored && 'flex-row-reverse'">
    <!-- Who: name, standing, role and streak. -->
    <div class="flex min-w-0 flex-1 flex-col gap-1 leading-tight" :class="mirrored && 'items-end text-right'">
      <p class="flex max-w-full items-baseline gap-1.5 truncate text-[13px]" :class="mirrored && 'flex-row-reverse'" :title="riotId">
        <template v-if="hidden">
          <UIcon name="i-lucide-eye-off" class="size-3 shrink-0 self-center text-dimmed" />
          <span class="text-muted">Anonymous</span>
        </template>
        <template v-else>
          <span class="truncate font-medium text-highlighted">{{ identity.gameName }}<span v-if="identity.tagLine" class="font-normal text-dimmed">#{{ identity.tagLine }}</span></span>
          <TruemainMark v-if="mark" :mark="mark" />
        </template>
      </p>

      <div class="flex h-5 items-center gap-1.5" :class="mirrored && 'flex-row-reverse'">
        <template v-if="ranked">
          <RankIcon :tier="ranked.tier" :size="18" />
          <span class="text-xs font-semibold" :class="tierColor(ranked.tier)" :title="rankTitle">
            {{ formatRank(ranked.tier, ranked.division) }}
          </span>
          <span class="text-[11px] tabular-nums text-dimmed">{{ formatLeaguePoints(ranked.leaguePoints) }}</span>
          <span v-if="ranked.queueType === 'RANKED_FLEX_SR'" class="rounded-sm px-1 text-[9px] font-semibold uppercase tracking-wide text-dimmed ring-1 ring-default" title="No Solo/Duo standing: their Flex one">Flex</span>
        </template>
        <span v-else-if="rank" class="text-[11px] text-muted" :title="rankTitle">Placements · {{ rank.wins + rank.losses }} played</span>
        <USkeleton v-else-if="rankRead?.state === 'pending'" class="h-3 w-20" />
        <span v-else-if="rankRead?.state === 'ok'" class="text-[11px] text-dimmed">Unranked</span>
      </div>

      <div v-if="fit || streak" class="flex flex-wrap items-center gap-1" :class="mirrored && 'flex-row-reverse'">
        <span
          v-if="fit"
          class="inline-flex items-center gap-1 rounded-md px-1.5 py-0.5 text-[10px] font-semibold ring-1"
          :class="fit.kind === 'autofill' ? 'bg-primary/10 text-primary ring-primary/30' : 'bg-elevated/60 text-muted ring-default'"
          :title="fitTitle"
        >
          <UIcon v-if="fit.kind === 'autofill'" name="i-lucide-shuffle" class="size-3" />
          <img v-else-if="lane(fit.position)" :src="getPositionIconUrl(fit.position)" alt="" class="size-3 opacity-80">
          {{ fit.kind === 'main' ? 'Main role' : fit.kind === 'secondary' ? 'Secondary role' : 'Autofill' }}
          <template v-if="fit.kind === 'autofill' && lane(fit.usual)">
            <span class="font-normal opacity-70">· {{ positionLabel(lane(fit.usual)!, { short: true }) }} main</span>
          </template>
        </span>
        <span
          v-if="streak"
          class="inline-flex items-center gap-1 rounded-md px-1.5 py-0.5 text-[10px] font-semibold tabular-nums ring-1"
          :class="streak.wins ? 'bg-data-good/10 text-data-good ring-data-good/30' : 'bg-elevated/60 text-muted ring-default'"
          :title="streak.wins ? `Won their last ${streak.games} games` : `Lost their last ${streak.games} games`"
        >
          <UIcon :name="streak.wins ? 'i-lucide-flame' : 'i-lucide-trending-down'" class="size-3" />
          {{ streak.wins ? 'Won' : 'Lost' }} {{ streak.games }} in a row
        </span>
      </div>
    </div>

    <!-- How they do: on this champion, then their latest games. -->
    <div class="flex w-32 shrink-0 flex-col gap-1.5" :class="mirrored ? 'items-start' : 'items-end'">
      <template v-if="form">
        <div v-if="champion" class="flex items-baseline gap-1.5 tabular-nums" :class="mirrored && 'flex-row-reverse'" :title="championTitle">
          <span class="text-[13px] font-semibold" :class="winRateTone(champion.winRate)">{{ formatPercentage(champion.winRate, 0) }}</span>
          <span class="text-[11px] text-muted">{{ champion.games }} {{ champion.games === 1 ? 'game' : 'games' }}</span>
        </div>
        <span
          v-else
          class="inline-flex items-center gap-1 rounded-md bg-elevated/60 px-1.5 py-0.5 text-[10px] font-semibold text-muted ring-1 ring-default"
          :title="championTitle"
        >
          <UIcon name="i-lucide-sparkles" class="size-3" />First time
        </span>
        <p v-if="champion" class="text-[11px] tabular-nums text-dimmed" :title="championTitle">
          <span :class="champion.kda >= GOOD_KDA ? 'text-data-good' : 'text-muted'">{{ formatKdaRatio(champion.kda) }}</span> KDA
        </p>
        <div v-if="form.recent.length" class="flex items-center gap-1.5" :class="mirrored && 'flex-row-reverse'">
          <LoadingRecent :games="form.recent" />
          <span v-if="recentRate !== null" class="text-[10px] tabular-nums text-dimmed" :title="`${formatPercentage(recentRate, 0)} of their last ${form.recent.length} games won`">{{ formatPercentage(recentRate, 0) }}</span>
        </div>
      </template>
      <template v-else-if="formRead?.state === 'pending'">
        <USkeleton class="h-3 w-16" />
        <USkeleton class="h-2.5 w-10" />
        <USkeleton class="h-4 w-20" />
      </template>
      <span v-else-if="formRead?.state === 'failed'" class="text-[11px] text-dimmed">History unavailable</span>
    </div>
  </div>
</template>
