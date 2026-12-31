<script setup lang="ts">
import { getPositionIconUrl } from '#shared/utils/ddragon'
import { isChampionPosition, positionLabel } from '#shared/utils/positions'
import type { RecentGame } from '~/types/loading'
import { formatRelativeTime } from '#common/utils/relative-time'
import { resultTone } from '#common/utils/result-tone'

/**
 * A player's latest games as the champions they played, the newest next to the
 * lane: under each a long blue bar for a win, a short red one for a loss. The
 * games on another champion than this one are dimmed. Hovering one names the
 * game — champion, result, role, KDA, when — above the row, clear of the matchup under the board.
 */
const props = withDefaults(defineProps<{
  games: RecentGame[]
  /** The champion they are on in this game. */
  championId: number | null
  mirrored?: boolean
}>(), { mirrored: false })

const { portraitOf, nameOf } = useChampionStatics()

const tiles = computed(() => (props.mirrored ? props.games : [...props.games].reverse()))

const when = new Intl.DateTimeFormat('en', { dateStyle: 'medium', timeStyle: 'short' })
const playedOn = (game: RecentGame) =>
  `${when.format(game.playedAt)} · ${formatRelativeTime(new Date(game.playedAt).toISOString())}`
const lane = (game: RecentGame) => (game.position && isChampionPosition(game.position) ? game.position : null)
const kda = (game: RecentGame) => `${game.kills} / ${game.deaths} / ${game.assists}`
const label = (game: RecentGame) => `${nameOf(game.championId)}, ${resultTone(game.win).label}, ${kda(game)}`
</script>

<template>
  <div role="group" class="flex" :class="mirrored ? 'justify-start' : 'justify-end'" :aria-label="`Last ${games.length} games`">
    <UTooltip
      v-for="(game, index) in tiles"
      :key="index"
      :delay-duration="0"
      :content="{ side: 'top' }"
      :ui="{ content: 'p-0 h-auto max-w-none bg-transparent ring-0 shadow-none text-default' }"
    >
      <span role="img" :aria-label="label(game)" class="flex w-1/10 flex-col items-center gap-[3px] px-px">
        <img
          v-if="portraitOf(game.championId)"
          :src="portraitOf(game.championId)!"
          alt=""
          class="img-skeleton aspect-square w-full rounded-[4px]"
          :class="game.championId !== championId && 'opacity-55'"
        >
        <span v-else class="aspect-square w-full rounded-[4px] bg-elevated" />
        <span class="h-[3px] rounded-full" :class="[resultTone(game.win).edge, game.win ? 'w-full' : 'w-2/5']" />
      </span>
      <template #content>
        <GameTooltipSurface>
          <div class="flex items-center gap-2.5">
            <img
              v-if="portraitOf(game.championId)"
              :src="portraitOf(game.championId)!"
              alt=""
              class="img-skeleton size-9 shrink-0 rounded"
            >
            <div class="min-w-0 leading-tight">
              <p class="flex items-center gap-1.5 text-sm font-semibold text-highlighted">
                {{ nameOf(game.championId) }}
                <span class="text-xs font-medium" :class="resultTone(game.win).text">{{ resultTone(game.win).label }}</span>
              </p>
              <p class="mt-0.5 flex items-center gap-1.5 text-xs tabular-nums text-muted">
                <template v-if="lane(game)">
                  <img :src="getPositionIconUrl(lane(game)!)" alt="" class="size-3.5 opacity-80">
                  <span>{{ positionLabel(lane(game)!, { short: true }) }}</span>
                  <span class="text-dimmed">·</span>
                </template>
                <span class="text-default">{{ kda(game) }}</span>
              </p>
            </div>
          </div>
          <p class="mt-2 text-[11px] text-muted">{{ playedOn(game) }}</p>
        </GameTooltipSurface>
      </template>
    </UTooltip>
  </div>
</template>
