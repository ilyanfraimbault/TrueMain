<script setup lang="ts">
import { getPositionIconUrl } from '#shared/utils/ddragon'
import { POSITIONS, positionLabel } from '#shared/utils/positions'
import type { DropdownMenuItem } from '@nuxt/ui'
import type { Lane, TeamRow } from '~/types/draft'

/**
 * Five picks of one side, left to right, each over the lane it holds. Ours
 * follow the lanes the client assigned; theirs follow the lanes the guesser
 * resolved, and the player corrects one by clicking its lane icon and picking
 * the lane it really plays — or by dragging it onto another — which swaps the
 * two (pinned, so the rest re-solve around the correction). A guessed lane
 * carries no doubt mark: it is simply the one to correct when it is wrong.
 */
const props = withDefaults(defineProps<{
  team: 'ally' | 'enemy'
  rows: TeamRow[]
  /** The card whose build is on screen, ringed. */
  selectedCell?: number | null
  /** The selected champion's lane opponent, when it is on this side. */
  opponentCell?: number | null
  /** Portraits to suggest in our own empty slot. */
  suggested?: number[]
  /** Enemy lanes resolved: the cards can be dragged to correct them. */
  correctable?: boolean
}>(), { selectedCell: null, opponentCell: null, suggested: () => [], correctable: false })

const emit = defineEmits<{ view: [championId: number], swap: [from: Lane, to: Lane] }>()

const { nameOf, loadingOf, portraitOf } = useChampionStatics()
const { entryOf, mainEntryOf } = useTierList()

/** The tier on the lane the card holds; an enemy on no lane yet reads its main lane's. */
function tierOf(row: TeamRow): string | null {
  if (row.championId === null) return null
  return (entryOf(row.championId, row.lane) ?? mainEntryOf(row.championId))?.tier ?? null
}

/** The card's floor is washed in its tier's colour (`card-floor`). */
function tierColor(row: TeamRow): string {
  const letter = tierOf(row)?.toLowerCase()
  return letter && 'sabcd'.includes(letter) ? `var(--color-tier-${letter})` : 'transparent'
}

function ringOf(index: number, row: TeamRow): 'selected' | 'opponent' | 'target' | null {
  if (dragging.value !== null && row.lane !== null && dragging.value !== row.lane) return 'target'
  if (props.selectedCell === index) return 'selected'
  if (props.opponentCell === index) return 'opponent'
  return null
}

const dragging = ref<Lane | null>(null)

/** WebKit starts no drag that carries no data, so the lane rides along as text. */
function onDragStart(event: DragEvent, lane: Lane | null) {
  dragging.value = lane
  if (!event.dataTransfer || !lane) return
  event.dataTransfer.effectAllowed = 'move'
  event.dataTransfer.setData('text/plain', lane)
}

function onDragOver(event: DragEvent) {
  if (event.dataTransfer) event.dataTransfer.dropEffect = 'move'
}

function onDrop(lane: Lane | null) {
  if (dragging.value && lane && dragging.value !== lane) emit('swap', dragging.value, lane)
  dragging.value = null
}

/**
 * A card opens its champion's build once the draft can place it: our own
 * always, anyone else locked on a lane — a hovered ally or an enemy with no
 * lane yet has no build to read.
 */
const readable = (row: TeamRow) => row.championId !== null && (row.me || (row.locked && row.lane !== null))

/** The lanes an enemy can be moved to, the one it holds marked. */
function laneChoices(row: TeamRow): DropdownMenuItem[] {
  return POSITIONS.map(lane => ({
    label: positionLabel(lane, { short: true }),
    avatar: { src: getPositionIconUrl(lane), alt: '' },
    type: 'checkbox' as const,
    checked: lane === row.lane,
    onSelect: () => {
      if (row.lane && lane !== row.lane) emit('swap', row.lane, lane)
    },
  }))
}

function label(row: TeamRow) {
  if (row.championId === null) return undefined
  return `Build for ${nameOf(row.championId)}${row.lane ? `, ${positionLabel(row.lane, { short: true })}` : ''}`
}
</script>

<template>
  <div class="grid grid-cols-5 gap-1.5">
    <div
      v-for="(row, index) in rows"
      :key="`${team}-${index}`"
      class="flex min-w-0 flex-col items-center gap-1.5"
      @dragover.prevent="onDragOver"
      @drop.prevent="onDrop(row.lane)"
    >
      <DraftCard
        class="h-[140px]"
        :style="{ '--tier': tierColor(row) }"
        :champion="row.championId === null ? null : { name: nameOf(row.championId), art: loadingOf(row.championId) }"
        :lane="row.lane"
        :ring="ringOf(index, row)"
        :tentative="row.championId !== null && !row.locked"
        :disabled="!readable(row)"
        :draggable="correctable && row.championId !== null"
        :aria-label="label(row)"
        @click="emit('view', row.championId!)"
        @dragstart="onDragStart($event, row.lane)"
        @dragend="dragging = null"
      >
        <template v-if="row.championId !== null">
          <div class="card-floor pointer-events-none absolute inset-0" />
          <TierBadge v-if="tierOf(row) && row.locked" stacked :tier="tierOf(row)!" class="absolute bottom-2 left-2" />
        </template>
        <template v-if="row.me && suggested.length" #empty>
          <div class="absolute inset-x-0 bottom-2 flex flex-col items-center gap-1">
            <span class="stat-label text-2xs!">Suggested</span>
            <div class="flex -space-x-1">
              <template v-for="id in suggested.slice(0, 3)" :key="id">
                <img v-if="portraitOf(id)" :src="portraitOf(id)!" :alt="nameOf(id)" class="img-skeleton size-5 rounded ring-1 ring-ink-950">
              </template>
            </div>
          </div>
        </template>
      </DraftCard>

      <span
        class="h-0.5 w-full rounded-full"
        :class="[team === 'ally' ? 'bg-ally' : 'bg-enemy', (row.championId === null || !row.locked) && 'opacity-25']"
        aria-hidden="true"
      />

      <!-- The lane, under a placed champion — an empty card already carries it. An enemy's is a menu to correct it. -->
      <div class="flex h-5 items-center justify-center">
        <UDropdownMenu
          v-if="correctable && row.lane && row.championId !== null"
          :items="laneChoices(row)"
          :content="{ align: 'center' }"
          :ui="{ itemLeadingAvatar: 'size-4 rounded-none bg-transparent' }"
        >
          <button
            type="button"
            class="flex size-6 items-center justify-center rounded transition-colors hover:bg-elevated focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-primary"
            :aria-label="`${nameOf(row.championId)} plays ${positionLabel(row.lane, { short: true })} — change`"
            :title="`${positionLabel(row.lane, { short: true })} — click to change`"
          >
            <img :src="getPositionIconUrl(row.lane)" alt="" class="size-4">
          </button>
        </UDropdownMenu>
        <img
          v-else-if="row.lane && row.championId !== null"
          :src="getPositionIconUrl(row.lane)"
          :alt="positionLabel(row.lane, { short: true })"
          :title="positionLabel(row.lane, { short: true })"
          class="size-4"
        >
      </div>
    </div>
  </div>
</template>
