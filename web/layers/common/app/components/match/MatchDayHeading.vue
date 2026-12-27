<script setup lang="ts">
// Date separator between two runs of same-day rows in a match history
// (`MatchHistoryList`). Deliberately quieter than the section's own <h2>. The rule carries the
// eye across the row's full width so the break reads as a break even where the
// label is six characters wide; the day's totals, where the host has them,
// close it on the right.
defineProps<{ label: string }>()
</script>

<template>
  <div class="flex items-center gap-2 pt-1.5 text-xs">
    <h3 class="font-semibold text-muted">
      {{ label }}
    </h3>
    <span class="h-0 flex-1 border-t border-default/60" aria-hidden="true" />
    <slot />
  </div>
</template>
