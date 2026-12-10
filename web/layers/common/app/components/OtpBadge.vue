<script setup lang="ts">
// The one-trick pony marker beside a player or their champion: the truemains
// table, the champion page's truemains and the profile's main champions.
defineProps<{ noop?: never }>()
</script>

<template>
  <span
    class="inline-flex shrink-0 items-center rounded-full bg-gold/20 px-1.5 py-px text-[9px] font-bold uppercase leading-none tracking-wide text-gold ring-1 ring-gold/50"
    title="One-trick pony"
  >
    OTP
  </span>
</template>
