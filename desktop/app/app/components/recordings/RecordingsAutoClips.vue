<script setup lang="ts">
import type { AutoClipKind } from '~/types/recordings'
import { AUTO_CLIP_KINDS, DEFAULT_AUTO_CLIPS, toggleAutoClip } from '~/utils/auto-clips'

/**
 * The automatic clips: once a game is finalised, the plays the player picks
 * here are proposed in its editor, titled from what the game's events show (a
 * Flash play also reads the player's Flash key). Off when none
 * is picked; turning it back on picks the defaults: multi-kills, Flash plays.
 */
const props = defineProps<{ kinds: AutoClipKind[] }>()
const emit = defineEmits<{ change: [kinds: AutoClipKind[]] }>()

const on = computed(() => props.kinds.length > 0)

function toggle(enabled: boolean) {
  emit('change', enabled ? [...DEFAULT_AUTO_CLIPS] : [])
}
</script>

<template>
  <section class="flex flex-col gap-3">
    <h3 class="stat-label">Automatic clips</h3>
    <USwitch
      :model-value="on"
      label="Prepare my best plays"
      description="Each play you pick waits in the game's editor, under Moments, ready to add to your clips. Nothing is saved until you add it."
      @update:model-value="toggle"
    />
    <div v-if="on" class="flex flex-col gap-2 pl-1">
      <UCheckbox
        v-for="kind in AUTO_CLIP_KINDS"
        :key="kind.value"
        :model-value="kinds.includes(kind.value)"
        :label="kind.label"
        :description="kind.description"
        size="sm"
        @update:model-value="emit('change', toggleAutoClip(kinds, kind.value, $event === true))"
      />
    </div>
  </section>
</template>
