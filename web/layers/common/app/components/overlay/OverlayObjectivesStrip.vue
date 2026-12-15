<script setup lang="ts">
/**
 * The neutral objectives' next spawns as one compact strip, icons only: a pill
 * per camp still to come — the game's own minimap icon and, until it spawns,
 * its `m:ss` countdown, rose-gold when it is soon — or, once it stands, the
 * icon lit with a green dot. A pill that does not matter yet stays, in grey,
 * so the strip keeps the player's landmarks. Every pill is as wide as the
 * widest countdown, so a ticking countdown never moves the strip.
 *
 * Under it, the soul race: blue side's drakes on the left, red side's on the
 * right, ringed in their side's colour, meeting at the pit's next drake. The
 * line is there from the start, so the strip is as tall at 0:00 as at the
 * soul: nothing in a game changes its height.
 *
 * The app reads the pills off the shell's timers (`OverlayObjectives`);
 * `/download` draws its sample's.
 */
defineProps<{
  pills: {
    key: string
    name: string
    icon: string
    state: 'countdown' | 'up' | 'waiting'
    /** `m:ss` until it spawns; null once it stands. */
    countdown: string | null
    soon: boolean
  }[]
  blue: { element: string, icon: string }[]
  red: { element: string, icon: string }[]
  /** The pit's next drake, between the sides once a drake fell; null before. */
  next: { icon: string, label: string } | null
}>()

const PILL = {
  countdown: 'bg-elevated/70 ring-default',
  up: 'bg-primary/10 ring-primary/40',
  waiting: 'bg-elevated/40 ring-transparent',
} as const
</script>

<template>
  <div class="flex flex-col gap-1">
    <ol class="flex h-6 items-center justify-center gap-1">
      <li
        v-for="pill in pills"
        :key="pill.key"
        :data-objective="pill.key"
        :data-status="pill.state"
        class="flex h-6 w-16 items-center justify-center gap-1 rounded-full ring-1 ring-inset"
        :class="PILL[pill.state]"
      >
        <img
          :src="pill.icon"
          :alt="pill.name"
          class="size-4 shrink-0"
          :class="{
            'opacity-45 grayscale': pill.state === 'waiting',
            'drop-shadow-[0_0_4px_var(--ui-primary)]': pill.state === 'up',
          }"
          data-icon
        >
        <span
          v-if="pill.countdown !== null"
          class="text-[11px] leading-none tabular-nums"
          :class="pill.state === 'waiting' ? 'text-dimmed' : pill.soon ? 'font-semibold text-primary' : 'text-muted'"
          data-countdown
        >
          {{ pill.countdown }}
        </span>
        <span v-else class="size-1.5 rounded-full bg-success shadow-[0_0_4px] shadow-success" data-up><span class="sr-only">Up</span></span>
      </li>
    </ol>
    <!-- The soul race: blue side's drakes from the left, red side's from the right, the pit's next between them. -->
    <div class="grid h-3.5 grid-cols-[1fr_auto_1fr] items-center gap-1" data-soul-race>
      <span class="flex items-center justify-end gap-0.5" data-side="blue">
        <span class="h-px flex-1 bg-linear-to-r from-transparent to-ally/50" />
        <img v-for="(drake, index) in blue" :key="index" :src="drake.icon" :alt="drake.element" class="size-3.5 rounded-full ring-1 ring-ally/70">
      </span>
      <span class="flex size-3.5 items-center justify-center">
        <img v-if="next" :src="next.icon" :alt="next.label" class="size-3.5" data-next>
        <span v-else class="size-1 rounded-full bg-accented" />
      </span>
      <span class="flex items-center gap-0.5" data-side="red">
        <img v-for="(drake, index) in red" :key="index" :src="drake.icon" :alt="drake.element" class="size-3.5 rounded-full ring-1 ring-enemy/70">
        <span class="h-px flex-1 bg-linear-to-r from-enemy/50 to-transparent" />
      </span>
    </div>
  </div>
</template>
