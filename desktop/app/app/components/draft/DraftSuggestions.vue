<script setup lang="ts">
import type { DraftSuggestionItem } from '~/types/draft'
import type { ChampionPosition } from '#shared/utils/positions'
import { comfortOf, comfortShort } from '~/utils/draft-comfort'
import { nextTick, useTemplateRef, watch } from 'vue'
import { damageNote } from '~/utils/draft-damage'
import { describeReason } from '~/utils/draft-reasons'

/**
 * "Your pick" or "Your ban": what the draft endpoints ranked for our lane,
 * best first, as a podium of posters, each with the reason that carries it.
 * Both phases work as the client does, and look the same: during our pick or
 * ban a click on a card selects that champion (hovers it in the client), its
 * corner opening the build against this draft; out of turn the click opens the
 * build. The champion the client shows selected is ringed, and the one button
 * under the list — "Lock in" or "Ban" — commits it; no card carries a control
 * of its own. The search reaches every other champion the same way, and a
 * selection the podium does not rank is listed beside it. A champion that
 * cannot be selected says why on its card or row. The app never picks or bans
 * on its own.
 *
 * Picks: "My pool" ranks the player's own champions (their most-mastered on
 * the lane); off, every champion played on the lane. Bans: the threats to the
 * pick the player declared, else to their pool; never a champion an ally
 * hovers or locks. Either way the order is the endpoint's.
 *
 * When the client assigns no lane (blind pick, a custom game), the header
 * offers the lane to rank for, preset to the one our allies leave free.
 */
const props = defineProps<{
  mode: 'pick' | 'ban'
  suggestions: DraftSuggestionItem[]
  /** Bans only: what they protect (`pick`, `pool`, `none`) and who. */
  target?: { kind: string, championIds: number[] } | null
  /** The client has told us the player's champions: "My pool" can be on. */
  hasPool: boolean
  pending: boolean
  position: string
  /** The client gave us no lane: the player chooses the one the ranking is for. */
  laneChoice?: boolean
  error: string | null
  /** Our locked allies, ourselves excluded — what a pick's damage note is read against. */
  allies: { championId: number, position: string | null }[]
}>()

const myPool = defineModel<boolean>('myPool', { default: true })
const emit = defineEmits<{ 'preview': [championId: number], 'choose-lane': [lane: string | null] }>()

const { nameOf, loadingOf, champions } = useChampionStatics()
const { writable, kind, hovered: clientHovered } = useChampSelectActions()
const { selects, status, click } = useDraftCardClick(() => props.mode, championId => emit('preview', championId))
const { entryOf, status: tierListStatus } = useTierList()
const { profileOf } = useDamageProfiles()
const { games } = usePlayerRecord()

/** What each pick does to our damage mix, when it answers a one-sided team. Never part of the order, never on a ban. */
const notes = computed(() => {
  if (props.mode !== 'pick') return new Map()
  const allies = props.allies.map(ally => profileOf(ally.championId, ally.position))
  return new Map(props.suggestions.map(item => [
    item.championId,
    damageNote(allies, profileOf(item.championId, props.position)),
  ]))
})

/** The player's own recent games on each pick, from their client: a chip on the card, never part of the order. */
const comforts = computed(() => {
  if (props.mode !== 'pick') return new Map<number, string>()
  return new Map(props.suggestions.flatMap((item) => {
    const comfort = comfortOf(games.value, item.championId)
    return comfort ? [[item.championId, comfortShort(comfort)] as const] : []
  }))
})

/** The lane the header's picker shows as chosen: none until there is one. */
const chosenLane = computed(() => (props.position || null) as ChampionPosition | null)

const search = ref('')

const shown = computed(() => {
  const query = search.value.trim().toLowerCase()
  return query ? props.suggestions.filter(item => nameOf(item.championId).toLowerCase().includes(query)) : props.suggestions
})

/** What the bans protect, in a few words. */
const targetLabel = computed(() => {
  const target = props.target
  if (props.mode !== 'ban' || !target) return null
  if (target.kind === 'pick' && target.championIds[0]) return `Protecting your ${nameOf(target.championIds[0])}`
  if (target.kind === 'pool') return 'Threats to your pool'
  return 'Most banned on this lane'
})

/** The champion the client shows selected on our pick or ban: the ringed card, the one the commit button commits. */
const selected = computed(() => (writable.value && kind.value === props.mode ? clientHovered.value : null))

/**
 * Champions the search names that the podium does not rank — so any champion
 * can be selected from here, not only the lane's candidates — led by our
 * selection when the podium does not show it.
 */
const others = computed(() => {
  if (!writable.value) return []
  const query = search.value.trim().toLowerCase()
  const onPodium = new Set(shown.value.map(item => item.championId))
  const ranked = new Set(props.suggestions.map(item => item.championId))
  const named = query
    ? [...champions.value.values()]
        .filter(champion => !ranked.has(champion.id) && champion.name.toLowerCase().includes(query))
        .sort((a, b) => a.name.localeCompare(b.name))
        .slice(0, 12)
    : []
  const hover = selected.value !== null && !onPodium.has(selected.value) ? champions.value.get(selected.value) : undefined
  return hover ? [hover, ...named.filter(champion => champion.id !== hover.id)] : named
})

/**
 * Why the podium is empty. The pool is filtered through the tier list, so
 * without it nothing is ranked — that is a load to wait for, not a search
 * that missed.
 */
const empty = computed(() => {
  if (!props.position) return { icon: 'i-lucide-map-pin', text: props.mode === 'ban' ? 'Choose your lane to rank the bans' : 'Choose your lane to rank the picks' }
  if (props.error) return { icon: 'i-lucide-wifi-off', text: props.mode === 'ban' ? 'Could not rank the bans' : 'Could not rank the picks' }
  if (tierListStatus.value === 'error') return { icon: 'i-lucide-wifi-off', text: 'The tier list did not load — retrying' }
  if (tierListStatus.value !== 'ready') return { icon: 'i-lucide-loader-circle', text: 'Loading the tier list…' }
  if (props.pending) return { icon: 'i-lucide-loader-circle', text: props.mode === 'ban' ? 'Ranking the bans for this draft…' : 'Ranking the picks for this draft…' }
  if (props.mode === 'ban') return { icon: 'i-lucide-search-x', text: 'No ban to suggest for this draft' }
  if (search.value.trim()) return { icon: 'i-lucide-search-x', text: 'No champion matches' }
  if (myPool.value && props.hasPool) return { icon: 'i-lucide-search-x', text: 'None of your champions is played on this lane' }
  return { icon: 'i-lucide-search-x', text: 'No champion to rank on this lane' }
})

/** A selection made off-screen (in the client, or past the scroll) is brought into view, so the ring is seen. */
const scroller = useTemplateRef<HTMLElement>('scroller')
watch(selected, (championId) => {
  if (championId === null) return
  void nextTick(() => scroller.value?.querySelector(`[data-champion="${championId}"]`)?.scrollIntoView({ block: 'nearest', inline: 'nearest', behavior: 'smooth' }))
}, { immediate: true })

/** A card's strongest reason, in words. */
const leadOf = (item: DraftSuggestionItem) => (item.reasons[0] ? describeReason(item.reasons[0], nameOf, props.position) : null)

/** The podium: the best card full height, each next one a step lower, down to a floor. */
const heightOf = (index: number) => Math.max(0.78, 1 - index * 0.035)
</script>

<template>
  <section class="flex h-full min-h-0 flex-col gap-3">
    <header class="flex items-center gap-4">
      <h2 class="text-base font-semibold text-highlighted">{{ mode === 'ban' ? 'Your ban' : 'Your pick' }}</h2>
      <UTooltip v-if="targetLabel" text="Never a champion an ally is hovering or has locked">
        <span class="text-xs text-muted">{{ targetLabel }}</span>
      </UTooltip>
      <UIcon v-if="pending" name="i-lucide-loader-circle" class="size-4 text-dimmed" />
      <UTooltip v-if="laneChoice" text="The client gave you no lane: the ranking is for this one">
        <RolePicker
          :position="chosenLane"
          hide-all
          @update:position="emit('choose-lane', $event)"
        />
      </UTooltip>

      <div class="ml-auto flex items-center gap-3">
        <UTooltip v-if="mode === 'pick'" :text="hasPool ? 'Your ten most-played champions on this lane' : 'Needs the League client: your champions come from it'">
          <USwitch
            :model-value="myPool && hasPool"
            label="My pool"
            size="sm"
            :disabled="!hasPool"
            :ui="{ label: 'stat-label' }"
            @update:model-value="myPool = $event"
          />
        </UTooltip>
        <UInput v-model="search" icon="i-lucide-search" placeholder="Search a champion" size="sm" class="w-48" />
      </div>
    </header>

    <!-- A scroller clips what is drawn outside its box, the selected card's ring and lift included: the padding is
         their room, the negative margin keeps the cards aligned with the header. -->
    <div v-if="shown.length || others.length" ref="scroller" class="-mx-1 flex min-h-0 flex-1 items-end gap-2.5 overflow-x-auto px-1 pb-1 pt-2">
      <div
        v-for="(item, index) in shown"
        :key="item.championId"
        class="h-full shrink-0"
        :data-champion="item.championId"
      >
        <DraftSuggestionCard
          :champion="{ name: nameOf(item.championId), art: loadingOf(item.championId) }"
          :lead="leadOf(item)"
          :thin="item.thin"
          :tier="entryOf(item.championId, position)?.tier ?? null"
          :focused="selected === item.championId"
          :height="heightOf(index)"
          :note="notes.get(item.championId) ?? null"
          :comfort="comforts.get(item.championId) ?? null"
          :status="status(item.championId)"
        >
          <!-- During our pick or ban the card's click selects the champion; otherwise it previews the build. -->
          <button
            type="button"
            class="absolute inset-0 rounded-lg outline-none focus-visible:ring-2 focus-visible:ring-primary"
            :aria-label="selects(item.championId) ? `Select ${nameOf(item.championId)}` : `Build for ${nameOf(item.championId)}`"
            @click="click(item.championId)"
          />
          <template v-if="selects(item.championId)" #corner>
            <UTooltip text="See the build" :content="{ side: 'top' }">
              <UButton
                size="xs"
                color="neutral"
                variant="soft"
                icon="i-lucide-book-open"
                class="bg-ink-950/70 backdrop-blur-sm"
                :aria-label="`Build for ${nameOf(item.championId)}`"
                @click.stop="emit('preview', item.championId)"
              />
            </UTooltip>
          </template>
        </DraftSuggestionCard>
      </div>

      <div v-if="others.length" class="flex h-full shrink-0 flex-col justify-end gap-1.5">
        <span class="stat-label px-1">Not ranked for this draft</span>
        <div class="grid grid-flow-col grid-rows-3 gap-1.5">
          <button
            v-for="champion in others"
            :key="champion.id"
            type="button"
            class="flex w-44 items-center gap-2 rounded-lg bg-elevated p-1.5 text-left outline-none ring-1 transition-colors hover:bg-accented focus-visible:ring-2 focus-visible:ring-primary"
            :class="selected === champion.id ? 'ring-primary' : 'ring-default'"
            :aria-label="selects(champion.id) ? `Select ${champion.name}` : `Build for ${champion.name}`"
            @click="click(champion.id)"
          >
            <ChampionPortrait :champion-id="champion.id" size="sm" class="size-8! rounded-md!" />
            <span class="min-w-0 flex-1 truncate text-xs font-semibold text-highlighted">{{ champion.name }}</span>
            <span v-if="status(champion.id)" class="shrink-0 text-[10px]" :class="status(champion.id)!.tone === 'muted' ? 'text-dimmed' : 'text-primary'">
              {{ status(champion.id)!.text }}
            </span>
          </button>
        </div>
      </div>
    </div>

    <div v-else class="flex flex-1 flex-col items-center justify-center gap-2 text-center">
      <UIcon :name="empty.icon" class="size-6 text-dimmed" />
      <p class="text-sm text-muted">{{ empty.text }}</p>
      <p v-if="error" class="max-w-sm text-xs text-dimmed">{{ error }}</p>
    </div>

    <!-- The client's own layout: one commit button under the champions, never on one of them. -->
    <footer v-if="writable && kind === mode" class="flex justify-center">
      <DraftCommitButton :mode="mode" />
    </footer>
  </section>
</template>
