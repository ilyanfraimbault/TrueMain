<script setup lang="ts">
// Small opaque pill overlaid on an icon's bottom-centre — the skill key
// (Q/W/E/R) on a spell icon, or the slot number on a build-path item. Lives
// at the top level so it auto-registers as <ItemRankBadge>. Positioned
// absolutely, so it expects a `relative`-positioned parent.
//
// `pointer-events-none`: the badge sits on top of the icon it labels, which is
// usually a tooltip trigger. Without it, the bottom strip of every skill icon
// is a dead zone that opens no tooltip and, worse, reads as leaving the icon
// mid-hover.
defineProps<{
  /** Badge label — a skill key (Q/W/E/R) or an item-slot number. */
  value: string | number
}>()
</script>

<template>
  <span class="pointer-events-none absolute bottom-0 left-1/2 inline-flex h-3.5 min-w-3.5 -translate-x-1/2 items-center justify-center rounded bg-default px-0.5 text-2xs leading-none font-bold text-default uppercase ring-1 ring-default">
    {{ value }}
  </span>
</template>
