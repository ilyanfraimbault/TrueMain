<script setup lang="ts">
import {
  PLACEHOLDER_BUILDS,
  PLACEHOLDER_CHAMPION_STATIC,
  PLACEHOLDER_ITEMS_MAP,
  PLACEHOLDER_RUNE_TREE,
  PLACEHOLDER_SUMMONERS_MAP,
} from '#common/utils/build-placeholder'

// The loading state of the build section — `ChampionBuildTabs` itself, in
// `pending` mode, over a placeholder aggregate.
//
// Rendering the real components with unresolvable ids, rather than a stack of
// grey blocks: the panels' own loading state (real layout, every DDragon icon
// still pulsing in its slot) is then the same picture as the skeleton, so a
// cold load does not visibly rebuild itself once the API answers — the only
// thing that changes when the data lands is that the icons and numbers fill in.
//
// It also cannot drift: move a section and the skeleton moves with it.
</script>

<template>
  <!-- `inert`, not just `aria-hidden`: the scaffolding renders real tab
       triggers, so hiding it from assistive tech while leaving it focusable and
       clickable would put a keyboard user inside a fake tablist. -->
  <div
    inert
    aria-hidden="true"
  >
    <ChampionBuildTabs
      pending
      :builds="PLACEHOLDER_BUILDS"
      :champion-static="PLACEHOLDER_CHAMPION_STATIC"
      :items-map="PLACEHOLDER_ITEMS_MAP"
      :summoners-map="PLACEHOLDER_SUMMONERS_MAP"
      summoners-pending
      :rune-tree="PLACEHOLDER_RUNE_TREE"
    />
  </div>
</template>
