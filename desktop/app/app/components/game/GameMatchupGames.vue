<script setup lang="ts">
import { formatRank } from '#shared/utils/ranks'
import { formatShortAge } from '#common/utils/relative-time'
import { resultTone } from '#common/utils/result-tone'
import { tierColor } from '#common/utils/tiers'
import { readValue, type RecentGame } from '~/types/loading'
import type { BoardSeat } from '~/utils/game-board'
import { seatName } from '~/utils/game-board'
import { isRanked } from '~/utils/player-intel'

/**
 * One player of the matchup and their last ten games, newest first: result,
 * champion, KDA, how long ago. Keeps the height of ten rows whatever was read,
 * so pointing from lane to lane never moves the page.
 */
const props = withDefaults(defineProps<{ seat: BoardSeat, mirrored?: boolean }>(), { mirrored: false })

const { portraitOf, nameOf } = useChampionStatics()

const known = computed(() => (props.seat.line?.kind === 'known' ? props.seat.line : null))
const name = computed(() => seatName(props.seat, props.seat.championId === null ? '' : nameOf(props.seat.championId)))
const rank = computed(() => {
  const queue = known.value && readValue(known.value.rank)
  return queue && isRanked(queue) ? queue : null
})
const games = computed(() => (known.value && readValue(known.value.form)?.recent) ?? [])
const wins = computed(() => games.value.filter(game => game.win).length)
/** What stands in for the games when there are none. */
const empty = computed(() => {
  if (!known.value) return 'This player hides their name, so nothing is read about them.'
  if (known.value.form.state === 'pending') return null
  return known.value.form.state === 'failed' ? 'The client could not read their history.' : 'No recent game on Summoner\'s Rift.'
})

const ago = (game: RecentGame) => formatShortAge(new Date(game.playedAt).toISOString())
</script>

<template>
  <div class="flex min-w-0 flex-col">
    <div class="flex h-7 items-center gap-2 whitespace-nowrap" :class="mirrored && 'flex-row-reverse'">
      <span class="truncate text-sm font-semibold" :class="known ? 'text-highlighted' : 'text-muted'">{{ known ? name : 'Anonymous' }}</span>
      <span v-if="rank" class="truncate text-xs font-medium" :class="tierColor(rank.tier)">{{ formatRank(rank.tier, rank.division, { lp: rank.leaguePoints }) }}</span>
      <span v-if="games.length" class="text-xs tabular-nums text-muted" :class="mirrored ? 'mr-auto' : 'ml-auto'">{{ wins }}W {{ games.length - wins }}L</span>
    </div>
    <ul class="h-[15.625rem]">
      <li
        v-for="(game, index) in games"
        :key="index"
        class="flex h-[1.5625rem] items-center gap-2 border-t border-default text-xs"
        :class="mirrored && 'flex-row-reverse'"
      >
        <span class="w-3 shrink-0 text-center font-semibold" :class="resultTone(game.win).text">{{ game.win ? 'W' : 'L' }}</span>
        <img v-if="portraitOf(game.championId)" :src="portraitOf(game.championId)!" alt="" class="img-skeleton size-5 shrink-0 rounded-[4px]">
        <span v-else class="size-5 shrink-0 rounded-[4px] bg-elevated" />
        <span
          class="min-w-0 flex-1 truncate"
          :class="[mirrored && 'text-right', game.championId === seat.championId ? 'text-highlighted' : 'text-default']"
        >{{ nameOf(game.championId) }}</span>
        <span class="w-[4.25rem] shrink-0 whitespace-nowrap text-center tabular-nums text-default">{{ game.kills }} / {{ game.deaths }} / {{ game.assists }}</span>
        <span class="w-13 shrink-0 whitespace-nowrap tabular-nums text-muted" :class="!mirrored && 'text-right'">{{ ago(game) }}</span>
      </li>
      <li v-if="!games.length && empty" class="border-t border-default pt-3 text-[13px] text-muted" :class="mirrored && 'text-right'">{{ empty }}</li>
      <template v-else-if="!games.length">
        <li v-for="index in 10" :key="index" class="flex h-[1.5625rem] items-center border-t border-default">
          <USkeleton class="h-3 w-full" />
        </li>
      </template>
    </ul>
  </div>
</template>
