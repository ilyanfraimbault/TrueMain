<script setup lang="ts">
import type { BoardSeat } from '~/utils/game-board'
import { matchupGroups } from '~/utils/lane-matchup'

/**
 * The matchup's figures, ours against theirs, each with a bar growing out from
 * its name in the middle. The side behind is dimmed; no colour judges either.
 */
const props = defineProps<{ ally: BoardSeat, enemy: BoardSeat }>()

const groups = computed(() => matchupGroups(props.ally, props.enemy))
</script>

<template>
  <div class="flex flex-col gap-2">
    <div v-for="group in groups" :key="group.title">
      <p class="text-center text-2xs text-muted">{{ group.title }}</p>
      <dl>
        <div v-for="line in group.lines" :key="line.label" class="flex h-[1.375rem] items-center gap-2">
          <dt class="order-3 w-16 shrink-0 text-center text-xs text-muted">{{ line.label }}</dt>
          <template v-for="side in (['ally', 'enemy'] as const)" :key="side">
            <dd
              class="w-12 shrink-0 text-sm font-semibold tabular-nums"
              :class="[side === 'ally' ? 'order-1' : 'order-5 text-right', line[side].text === null || line[side].behind ? 'text-dimmed' : 'text-highlighted']"
            >
              <USkeleton v-if="line[side].pending" class="h-3 w-9" :class="side === 'enemy' && 'ml-auto'" />
              <template v-else>{{ line[side].text ?? '–' }}</template>
            </dd>
            <dd class="flex h-1 min-w-0 flex-1 overflow-hidden rounded-full bg-elevated" :class="side === 'ally' ? 'order-2 justify-end' : 'order-4'" aria-hidden="true">
              <span class="h-full rounded-full" :class="line[side].behind ? 'bg-(--ui-text-dimmed)' : 'bg-(--ui-text-highlighted)'" :style="{ width: `${line[side].fill * 100}%` }" />
            </dd>
          </template>
        </div>
      </dl>
    </div>
  </div>
</template>
