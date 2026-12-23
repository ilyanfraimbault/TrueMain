<script setup lang="ts">
/**
 * The recap's header as it reads: back, the champion, the game's name and its
 * line, then the call on the full game — keep it (exempt from the disk
 * budget), open its folder, delete it (the clips saved from it stay). The app
 * fills it from the recording and acts on its buttons (`RecapHeader`);
 * `/download` from its sample. The champion's portrait and the game's line are
 * the caller's slots.
 */
withDefaults(defineProps<{
  title: string
  kept: boolean
  busy?: boolean
  /** The folder button's name, as the host's file manager is called. */
  revealLabel: string
  /** Where back leads; nowhere when null. */
  backTo?: string | null
}>(), { busy: false, backTo: null })

const emit = defineEmits<{ keep: [], reveal: [], delete: [] }>()
</script>

<template>
  <header class="flex items-center gap-3">
    <UButton :to="backTo ?? undefined" icon="i-lucide-arrow-left" color="neutral" variant="ghost" size="sm" aria-label="Back to recordings" />
    <slot name="portrait" />
    <div class="min-w-0 leading-tight">
      <h1 class="truncate text-lg font-semibold tracking-tight text-highlighted">
        {{ title }}
      </h1>
      <p class="flex items-center gap-1.5 truncate text-xs text-muted tabular-nums">
        <slot />
      </p>
    </div>

    <div class="ml-auto flex shrink-0 items-center gap-2">
      <UButton
        :icon="kept ? 'i-lucide-check' : 'i-lucide-pin'"
        :label="kept ? 'Kept · exempt from budget' : 'Keep full game'"
        :color="kept ? 'primary' : 'neutral'"
        :variant="kept ? 'soft' : 'outline'"
        size="sm"
        :loading="busy"
        :aria-pressed="kept"
        :title="kept ? 'Kept: never deleted to free space. Click to stop keeping it.' : 'Keep it out of the disk budget: it is never deleted to free space.'"
        @click="emit('keep')"
      />
      <UButton icon="i-lucide-folder-open" color="neutral" variant="ghost" size="sm" :aria-label="revealLabel" :title="revealLabel" @click="emit('reveal')" />
      <UButton icon="i-lucide-trash-2" label="Delete full game" color="error" variant="ghost" size="sm" @click="emit('delete')" />
    </div>
  </header>
</template>
