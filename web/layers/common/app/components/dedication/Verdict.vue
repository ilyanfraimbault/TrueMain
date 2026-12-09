<script setup lang="ts">
import type { DedicationReadModel } from '#shared/contract/api'
import { dedicationVerdict } from '#common/utils/dedication'

// The Truemain score's one-word verdict as a pill. OTP wears the exact gold of
// the leaderboard's OTP badge (`--color-gold`, #2730) — both read the same `isOtp` flag, so they must
// also look like the same thing; "Main" stays neutral.
const props = defineProps<{
  dedication: DedicationReadModel
}>()

const verdict = computed(() => dedicationVerdict(props.dedication))
</script>

<template>
  <span
    class="shrink-0 rounded-full px-1.5 py-0.5 text-[9px] font-bold uppercase leading-none tracking-wide ring-1"
    :class="verdict === 'OTP'
      ? 'bg-gold/20 text-gold ring-gold/50'
      : 'bg-elevated/60 text-muted ring-default'"
  >
    {{ verdict }}
  </span>
</template>
