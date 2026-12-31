<script setup lang="ts">
/**
 * The editor's header as it reads: the champion, the game's name and its line,
 * then what can be done with the full game — open its folder, delete it (the
 * clips saved from it stay) — and close. The app fills it from the recording and
 * acts on its buttons (`RecapHeader`); `/download` from its sample. The
 * champion's portrait and the game's line are the caller's slots.
 */
defineProps<{
  title: string
  /** The folder button's name, as the host's file manager is called. */
  revealLabel: string
}>()

const emit = defineEmits<{ reveal: [], delete: [], close: [] }>()
</script>

<template>
  <header class="flex items-center gap-3">
    <slot name="portrait" />
    <div class="min-w-0 leading-tight">
      <h2 class="truncate text-base font-semibold tracking-tight text-highlighted">
        {{ title }}
      </h2>
      <p class="flex items-center gap-1.5 truncate text-xs text-muted tabular-nums">
        <slot />
      </p>
    </div>

    <div class="ml-auto flex shrink-0 items-center gap-1">
      <UButton icon="i-lucide-folder-open" color="neutral" variant="ghost" size="sm" :aria-label="revealLabel" :title="revealLabel" @click="emit('reveal')" />
      <UButton icon="i-lucide-trash-2" label="Delete full game" color="error" variant="ghost" size="sm" @click="emit('delete')" />
      <UButton icon="i-lucide-x" color="neutral" variant="ghost" size="sm" aria-label="Close the editor" title="Close (Esc)" @click="emit('close')" />
    </div>
  </header>
</template>
