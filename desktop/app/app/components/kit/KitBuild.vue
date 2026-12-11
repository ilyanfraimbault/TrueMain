<script setup lang="ts">
import type { Kit } from '~/types/kit'
import { kitCoreView } from '~/utils/kit'

/**
 * A kit as the build view draws a build (#2185): the site's core blocks —
 * summoners, starter, boots, the rune page — over the kit's own tree, each
 * with its import button in its corner while the client is there: the rune
 * page and the item set as a build's are written, the spells into the
 * running champion select. Every write is that button's click.
 */
const props = defineProps<{ kit: Kit }>()

const { items, summoners, runeTree, pending } = useStaticData()
const { nameOf } = useChampionStatics()
const { available, inChampSelect, pending: importing, importItems, importSpells } = useKitImport()

const core = computed(() => kitCoreView(props.kit))
const champion = computed(() => nameOf(props.kit.championId))
</script>

<template>
  <div class="space-y-4">
    <BuildCore
      :summoner-spells="core.summonerSpells"
      :starter-items="core.starterItems"
      :skill-order="null"
      :boots="core.boots"
      :rune-page="core.runePage"
      :champion-static="null"
      :items-map="items"
      :summoners-map="summoners"
      :summoners-pending="pending"
      :rune-tree="runeTree"
      :champion-name="champion || null"
    >
      <template v-if="inChampSelect" #spells>
        <ClientImportButton
          label="Set these spells in champion select"
          side="right"
          :pending="importing === 'spells'"
          @click="importSpells(kit)"
        />
      </template>
    </BuildCore>

    <div class="relative">
      <ClientImportButton
        v-if="available"
        label="Import items into the client"
        :pending="importing === 'items'"
        class="absolute right-0 top-0 z-10"
        @click="importItems(kit, champion)"
      />
      <KitTree :tree="kit.tree" :items="items" :boots="kit.boots" :size="28" />
    </div>
  </div>
</template>
