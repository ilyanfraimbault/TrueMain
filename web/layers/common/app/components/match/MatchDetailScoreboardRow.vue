<script setup lang="ts">
import type { MatchDetailParticipantReadModel } from '#shared/contract/api'
import type {
  ChampionStaticListItem,
  RuneTreeResponse,
  StaticItemData,
  StaticSummonerSpellData,
} from '#shared/types/static-data'
import { formatPercentage } from '#shared/utils/percentages'
import { championDisplayName } from '#shared/utils/champion-name'
import { formatKda } from '#shared/utils/kda'

// One player of the scoreboard. The portrait, the spells and runes and the
// inventory are the match row's own columns (`MatchRowPortrait`,
// `MatchRowSpellsRunes`, `MatchItemGrid`), so a game reads the same collapsed
// and open; the rest is what only the detail carries.
const props = defineProps<{
  participant: MatchDetailParticipantReadModel
  champion: ChampionStaticListItem | null
  /** Highest damage on the side — the bar's full width. */
  maxDamage: number
  /** Whether the side won: the damage bar takes its result colour. */
  win: boolean
  items: Record<number, StaticItemData>
  summonerSpells: Record<number, StaticSummonerSpellData>
  runeTree: RuneTreeResponse
}>()

const championName = computed(() => championDisplayName(props.participant.championId, props.champion))
</script>

<template>
  <!-- The row sizes off its own width, not the viewport, like the match row
       around it: the same scoreboard opens on a phone, in the builder's
       games drawer and in the desktop app's window. The name keeps a floor and
       the columns come back as the row widens — spells and runes, CS and KP,
       the damage, then the items — each tier where the name still gets its
       5.5rem. -->
  <li class="@container">
    <div class="flex items-center gap-2 px-2.5 py-2">
      <!-- The scoreboard names the level, not the role: no `position`. -->
      <MatchRowPortrait
        :icon-url="champion?.iconUrl ?? null"
        :champion-name="championName"
        :position="null"
        :champion-level="participant.champLevel"
        :champion-id="participant.championId"
        :size="40"
      />
      <div class="hidden shrink-0 @[22.5rem]:block">
        <MatchRowSpellsRunes :self="participant" :summoner-spells="summonerSpells" :rune-tree="runeTree" />
      </div>
      <MatchDetailScoreboardIdentity :participant="participant" class="min-w-[5.5rem] flex-[1.2]" />

      <div class="flex w-[4.5rem] shrink-0 flex-col items-center text-xs">
        <span class="font-semibold tabular-nums">
          {{ participant.kills }}<span class="text-muted/70">/</span>{{ participant.deaths }}<span class="text-muted/70">/</span>{{ participant.assists }}
        </span>
        <span class="text-2xs text-muted tabular-nums">{{ formatKda(participant) }}</span>
      </div>

      <div class="hidden w-[3.5rem] shrink-0 flex-col items-center text-2xs text-muted tabular-nums @[26.5rem]:flex">
        <span>{{ participant.cs }} CS</span>
        <span>{{ formatPercentage(participant.killParticipation, 0) }} KP</span>
      </div>

      <div class="hidden shrink-0 @[33.5rem]:block">
        <MatchDetailScoreboardDamage
          :damage="participant.totalDamageDealtToChampions"
          :damage-per-min="participant.damagePerMin"
          :max-damage="maxDamage"
          :win="win"
        />
      </div>

      <!-- Right cluster, edge-aligned by one `ml-auto` so the score stays flush
           right even where the items are hidden. -->
      <div class="ml-auto flex shrink-0 items-center gap-2">
        <div class="hidden @[40rem]:block">
          <MatchItemGrid
            :item-ids="participant.items"
            :trinket-item-id="participant.trinketItemId"
            :role-bound-item-id="participant.roleBoundItemId"
            :items="items"
            :size="20"
          />
        </div>
        <MatchDetailScoreboardScore :participant="participant" />
      </div>
    </div>
  </li>
</template>
