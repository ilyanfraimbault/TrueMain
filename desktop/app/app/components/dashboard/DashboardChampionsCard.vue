<!--
  The dashboard's champions: the site's main champions (`ProfileMainChampions`)
  over the client's latest games, reading performance rather than play rate —
  each champion's games and KDA, and its win rate on the data axis. A row opens
  the champion's builds on the lane the player plays it.
-->
<script setup lang="ts">
import type { RouteLocationRaw } from 'vue-router'
import type { ProfileMainChampionReadModel } from '#shared/contract/api'
import type { ChampionStaticListItem } from '#shared/types/static-data'
import type { ChampionLine } from '~/utils/player-form'
import { formatPercentage } from '#shared/utils/percentages'
import { formatKdaRatio, kdaRatio } from '#shared/utils/kda'
import { winRateTone } from '#common/utils/rate-tone'

const props = defineProps<{
  lines: ChampionLine[]
  champions: ChampionStaticListItem[]
  /** How many champions to list, most played first. */
  shown: number
}>()

const linesById = computed(() => new Map(props.lines.map(line => [line.championId, line])))

/** The lines as the site's mains: games out of the sample, nothing retired or measured elsewhere. */
const mains = computed<ProfileMainChampionReadModel[]>(() => {
  const total = props.lines.reduce((sum, line) => sum + line.games, 0)
  return props.lines.slice(0, props.shown).map(line => ({
    championId: line.championId,
    games: line.games,
    sampleMatches: total,
    playRate: total ? line.games / total : 0,
    primaryPosition: line.position ?? '',
    isOtp: false,
    isSampleRetired: false,
    measuredAtUtc: '',
  }))
})

const { pathFor } = useChampionSlugs()
const linkTo = (main: ProfileMainChampionReadModel): RouteLocationRaw => ({
  path: pathFor(main.championId),
  query: main.primaryPosition ? { position: main.primaryPosition } : {},
})

const lineOf = (main: ProfileMainChampionReadModel) => linesById.value.get(main.championId)!
const winRate = (line: ChampionLine) => line.wins / line.games
</script>

<template>
  <!-- The card takes the height its column has left, up to 4rem a row: past
       that (a game opened beside it) the rows would drift apart. -->
  <ProfileMainChampions
    :mains="mains"
    :champions="champions"
    :link-to="linkTo"
    title="Champions"
    class="grow"
    :style="{ maxHeight: `${3 + mains.length * 4}rem` }"
  >
    <template #backdrop>
      <ChampionArt
        :champion-id="mains[0]?.championId"
        position="70% 18%"
        class="-z-10 h-32 opacity-55 blur-[2px] mask-b-from-20% mask-b-to-100%"
      />
    </template>
    <template #meta="{ main }">
      {{ main.games }} game{{ main.games === 1 ? '' : 's' }} · {{ formatKdaRatio(kdaRatio(lineOf(main))) }} KDA
    </template>
    <template #value="{ main }">
      <p class="text-right leading-tight" :class="winRateTone(winRate(lineOf(main)))">
        {{ formatPercentage(winRate(lineOf(main)), 0) }}
      </p>
      <p class="text-right text-2xs font-normal leading-tight text-dimmed">
        {{ lineOf(main).wins }}W {{ main.games - lineOf(main).wins }}L
      </p>
    </template>
  </ProfileMainChampions>
</template>
