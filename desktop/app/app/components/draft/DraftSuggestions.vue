<script setup lang="ts">
import type { DraftSuggestionItem } from '~/types/draft'
import type { ChampionPosition } from '#shared/utils/positions'
import { comfortOf, comfortText } from '~/utils/draft-comfort'
import { damageNote } from '~/utils/draft-damage'

/**
 * "Your pick" or "Your ban": what the draft endpoints ranked for our lane,
 * best first, as a podium of posters, each with the reason that carries it.
 * The app never picks or bans on its own: during our pick a
 * click on a card hovers that champion in the client, like a click in the
 * client would, and its corner opens the build against this draft;
 * out of turn the click opens the build. A ban, which cannot be undone, keeps a
 * "Ban" control under each card. The search reaches every other champion the
 * same way. The champion the client shows hovered is the selected card: ringed,
 * with its "Lock in" bar under it — the only place the pick is locked from;
 * a hover the podium does not rank is listed beside it to lock too.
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

const { nameOf, champions } = useChampionStatics()
const { writable, kind, hovered: clientHovered, availability } = useChampSelectActions()
const { hovers, status, click } = useDraftCardClick(() => props.mode, championId => emit('preview', championId))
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

/** The player's own recent games on each pick, from their client: said on hover, never part of the order. */
const comforts = computed(() => {
  if (props.mode !== 'pick') return new Map<number, string>()
  return new Map(props.suggestions.flatMap((item) => {
    const comfort = comfortOf(games.value, item.championId)
    return comfort ? [[item.championId, comfortText(nameOf(item.championId), comfort)] as const] : []
  }))
})

/** The lane the header's picker shows as chosen: none until there is one. */
const chosenLane = computed(() => (props.position || null) as ChampionPosition | null)

const search = ref('')
const hovered = ref<number | null>(null)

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

/** The champion the client shows hovered on our pick: the selected card, the one "Lock in" commits. */
const selected = computed(() => (props.mode === 'pick' && writable.value && kind.value === 'pick' ? clientHovered.value : null))

/**
 * Champions the search names that the podium does not rank — so any champion
 * can be hovered or banned from here, not only the lane's candidates — led by
 * our hover when the podium does not show it, so it can still be locked.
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
 * On our ban, why a searched champion cannot be banned ("Your Mid's pick",
 * "Banned"), written on its row in place of a control that could only say it
 * in a tooltip. Being out of turn is the strip's to say, not each row's.
 */
function banBlocked(championId: number) {
  if (props.mode !== 'ban') return null
  const { allowed, reason } = availability(championId)
  return !allowed && reason && !reason.startsWith('Not your turn') ? reason : null
}

/** The card in focus: the hovered one, else the best. */
const focused = computed(() => hovered.value ?? shown.value[0]?.championId ?? null)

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

    <!-- A scroller clips what is drawn outside its box, the focused card's ring included: the padding is that ring's
         room, the negative margin keeps the cards aligned with the header. -->
    <div v-if="shown.length || others.length" class="-mx-1 flex min-h-0 flex-1 items-end gap-2.5 overflow-x-auto px-1 pb-1 pt-1" @mouseleave="hovered = null">
      <div
        v-for="(item, index) in shown"
        :key="item.championId"
        class="h-full shrink-0"
        @mouseenter="hovered = item.championId"
      >
        <DraftSuggestionCard
          :champion-id="item.championId"
          :reasons="item.reasons"
          :thin="item.thin"
          :position="position"
          :entry="entryOf(item.championId, position)"
          :focused="focused === item.championId || selected === item.championId"
          :height="heightOf(index)"
          :note="notes.get(item.championId) ?? null"
          :comfort="comforts.get(item.championId) ?? null"
          :status="status(item.championId)"
        >
          <!-- During our pick the card's click hovers the champion; otherwise it previews the build. -->
          <button
            type="button"
            class="absolute inset-0 rounded-lg outline-none focus-visible:ring-2 focus-visible:ring-primary"
            :aria-label="hovers(item.championId) ? `Hover ${nameOf(item.championId)}` : `Build for ${nameOf(item.championId)}`"
            @focus="hovered = item.championId"
            @click="click(item.championId)"
          />
          <template v-if="hovers(item.championId)" #corner>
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
          <!-- A ban cannot be undone: it keeps a control of its own, under the card. Our hover's card locks it. -->
          <template v-if="mode === 'ban' || selected === item.championId" #action>
            <DraftChampionAction v-if="mode === 'ban'" :champion-id="item.championId" block />
            <DraftLockButton v-else block />
          </template>
        </DraftSuggestionCard>
      </div>

      <div v-if="others.length" class="flex h-full shrink-0 flex-col justify-end gap-1.5">
        <span class="stat-label px-1">Not ranked for this draft</span>
        <div class="grid grid-flow-col grid-rows-3 gap-1.5">
          <!-- Our hover's row holds its lock button, so it is no button itself. -->
          <component
            :is="mode === 'pick' && selected !== champion.id ? 'button' : 'div'"
            v-for="champion in others"
            :key="champion.id"
            :type="mode === 'pick' && selected !== champion.id ? 'button' : undefined"
            class="flex w-44 items-center gap-2 rounded-lg bg-elevated p-1.5 text-left ring-1"
            :class="[
              selected === champion.id ? 'ring-primary' : 'ring-default',
              mode === 'pick' && selected !== champion.id && 'outline-none transition-colors hover:bg-accented focus-visible:ring-2 focus-visible:ring-primary',
            ]"
            :aria-label="mode === 'pick' && selected !== champion.id ? (hovers(champion.id) ? `Hover ${champion.name}` : `Build for ${champion.name}`) : undefined"
            @click="mode === 'pick' && selected !== champion.id && click(champion.id)"
          >
            <ChampionPortrait :champion-id="champion.id" size="sm" class="size-8! rounded-md!" />
            <span class="min-w-0 flex-1 truncate text-xs font-semibold text-highlighted">{{ champion.name }}</span>
            <span v-if="status(champion.id)" class="shrink-0 text-[10px]" :class="status(champion.id)!.tone === 'muted' ? 'text-dimmed' : 'text-primary'">
              {{ status(champion.id)!.text }}
            </span>
            <span v-if="banBlocked(champion.id)" class="shrink-0 text-[10px] text-dimmed">{{ banBlocked(champion.id) }}</span>
            <DraftChampionAction v-else-if="mode === 'ban'" :champion-id="champion.id" />
            <DraftLockButton v-else-if="selected === champion.id" />
          </component>
        </div>
      </div>
    </div>

    <div v-else class="flex flex-1 flex-col items-center justify-center gap-2 text-center">
      <UIcon :name="empty.icon" class="size-6 text-dimmed" />
      <p class="text-sm text-muted">{{ empty.text }}</p>
      <p v-if="error" class="max-w-sm text-xs text-dimmed">{{ error }}</p>
    </div>
  </section>
</template>
