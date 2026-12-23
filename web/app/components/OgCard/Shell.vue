<script setup lang="ts">
import type { OgCardTile } from '../OgImage/theme'
import {
  BACKDROP,
  GOLD_HAIRLINE,
  INK,
  PANEL,
  PANEL_BORDER,
  ROSEGOLD,
  ROSEGOLD_LIGHT,
  TEXT,
  TEXT_DIM,
  TEXT_MUTED,
} from '../OgImage/theme'

/**
 * The frame both share cards draw: the wordmark row with a corner label,
 * the card's own identity block (the default slot), the measured tiles and the
 * footer. It lives outside `OgImage/` so nuxt-og-image does not take it for a
 * card of its own; styled inline like the cards, see `OgImage/theme.ts`.
 */
defineProps<{
  /** Top-right label (the patch, the platform), or nothing. */
  corner?: string | null
  /** The bottom row, already assembled: an unknown stat is a missing tile. */
  tiles: OgCardTile[]
  /** The footer's caption, left of the domain. */
  footer: string
}>()
</script>

<template>
  <!-- Satori sizes boxes content-box, so without `border-box` the padding is
       added to the 630 px height and the footer falls off the canvas. -->
  <div
    :style="{
      display: 'flex',
      flexDirection: 'column',
      boxSizing: 'border-box',
      width: '100%',
      height: '100%',
      padding: '56px 64px',
      backgroundColor: INK,
      backgroundImage: BACKDROP,
      color: TEXT,
      fontFamily: 'Inter, sans-serif',
    }"
  >
    <!-- Wordmark row. The M-check mark is drawn as a flat stroke rather than
         the gradient the header uses: Satori rasterises SVG gradients
         inconsistently, and a solid rose-gold stroke reads identically at
         this size. -->
    <div :style="{ display: 'flex', alignItems: 'center', justifyContent: 'space-between' }">
      <div :style="{ display: 'flex', alignItems: 'center' }">
        <svg
          width="44"
          height="44"
          viewBox="0 0 64 64"
        >
          <path
            d="M13 47V21l15 17L51 15"
            fill="none"
            :stroke="ROSEGOLD"
            stroke-width="8"
            stroke-linecap="round"
            stroke-linejoin="round"
          />
        </svg>
        <div :style="{ display: 'flex', marginLeft: '12px', fontSize: '34px', fontWeight: 700, letterSpacing: '-0.5px' }">
          <span :style="{ color: ROSEGOLD_LIGHT }">True</span>
          <span :style="{ color: TEXT }">Main</span>
        </div>
      </div>
      <div
        v-if="corner"
        :style="{ display: 'flex', fontSize: '22px', fontWeight: 600, color: TEXT_MUTED }"
      >
        {{ corner }}
      </div>
    </div>

    <div :style="{ display: 'flex', alignItems: 'center', marginTop: '52px' }">
      <slot />
    </div>

    <div
      v-if="tiles.length > 0"
      :style="{ display: 'flex', marginTop: 'auto' }"
    >
      <div
        v-for="tile in tiles"
        :key="tile.label"
        :style="{
          display: 'flex',
          flexDirection: 'column',
          justifyContent: 'center',
          flexGrow: 1,
          flexBasis: 0,
          marginRight: '20px',
          padding: '22px 28px',
          borderRadius: '22px',
          backgroundColor: PANEL,
          border: `1px solid ${tile.accent ? ROSEGOLD : PANEL_BORDER}`,
        }"
      >
        <div :style="{ display: 'flex', fontSize: '18px', fontWeight: 600, color: TEXT_DIM }">
          {{ tile.label }}
        </div>
        <div :style="{ display: 'flex', marginTop: '6px', fontSize: '52px', fontWeight: 700, color: tile.accent ? ROSEGOLD : TEXT }">
          {{ tile.value }}
        </div>
      </div>
    </div>

    <!-- Footer. `marginTop: auto` lives on whichever block comes last so a
         branded card (no tiles) still pins its footer to the bottom. -->
    <div
      :style="{
        display: 'flex',
        alignItems: 'center',
        justifyContent: 'space-between',
        marginTop: tiles.length > 0 ? '28px' : 'auto',
        paddingTop: '22px',
        borderTop: `1px solid ${GOLD_HAIRLINE}`,
        fontSize: '22px',
        color: TEXT_DIM,
      }"
    >
      <div :style="{ display: 'flex' }">
        {{ footer }}
      </div>
      <div :style="{ display: 'flex', fontWeight: 600, color: TEXT_MUTED }">
        truemain.lol
      </div>
    </div>
  </div>
</template>
