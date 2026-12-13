<script setup lang="ts">
/**
 * The one button that commits our pick or ban, as the client's: "Lock in"
 * on our pick, "Ban" on our ban, under the draft's champions, never on one of
 * them. A click on a champion selects it (the client shows it hovered); this
 * button completes what the client shows hovered, and only when clicked — so a
 * misclick on a card cannot lock or ban, and nothing happens as the timer runs
 * out: what the client does then is the client's rule, which its hint leaves to
 * the client. Locking an ally's pick intent asks first; a ban needs no further
 * question, the button being the second action already.
 *
 * Shown while the list's own kind is the one a click writes (`mode`); in the
 * planning phase it stays disabled, our pick turn not open yet.
 */
const props = defineProps<{ mode: 'pick' | 'ban' }>()

const { nameOf } = useChampionStatics()
const { writable, kind, hovered, canCommit, pending, allyHovering, allyName, commit } = useChampSelectActions()

const shown = computed(() => writable.value && kind.value === props.mode)
const isBan = computed(() => props.mode === 'ban')
const verb = computed(() => (isBan.value ? 'Ban' : 'Lock in'))
const busy = computed(() => pending.value?.kind === 'commit')
const ally = computed(() => (isBan.value || hovered.value === null ? null : allyHovering(hovered.value)))
const confirming = ref(false)

const reason = computed(() => {
  if (hovered.value === null) return isBan.value ? 'Click a champion to select your ban' : 'Click a champion to select your pick'
  if (!canCommit.value) return 'Your pick turn has not started'
  if (isBan.value) return `Ban ${nameOf(hovered.value)}: a ban cannot be undone`
  return 'TrueMain never locks for you: when the timer runs out, what happens to your hover is the client\'s rule'
})

function act() {
  confirming.value = false
  void commit()
}

function onOpen(open: boolean) {
  if (!open) {
    confirming.value = false
    return
  }
  if (!canCommit.value || pending.value) return
  if (ally.value) confirming.value = true
  else act()
}
</script>

<template>
  <UTooltip v-if="shown" :text="reason" :content="{ side: 'top' }">
    <!-- A disabled button takes no pointer events: the span is what the tooltip hangs on. -->
    <span class="inline-flex">
      <UPopover :open="confirming" :content="{ side: 'top', sideOffset: 6 }" @update:open="onOpen">
        <!-- Neutral, not TrueMain's colour: the selection's ring already carries the accent. -->
        <UButton
          color="neutral"
          variant="subtle"
          :icon="busy ? 'i-lucide-loader-circle' : isBan ? 'i-lucide-ban' : 'i-lucide-lock'"
          :label="verb"
          :disabled="!canCommit || busy"
          class="justify-center px-5 font-semibold"
          :class="!canCommit && 'pointer-events-none'"
          :ui="{ leadingIcon: busy ? 'animate-spin' : undefined }"
          :aria-label="hovered !== null ? `${verb} ${nameOf(hovered)}` : verb"
        />

        <template #content>
          <div v-if="ally && hovered !== null" class="flex max-w-60 flex-col gap-2.5 p-3">
            <p class="text-sm text-highlighted">{{ nameOf(hovered) }} is {{ allyName(ally) }}'s pick intent. Lock it in anyway?</p>
            <div class="flex justify-end gap-2">
              <UButton size="xs" color="neutral" variant="ghost" label="Cancel" @click="confirming = false" />
              <UButton size="xs" label="Lock in" @click="act" />
            </div>
          </div>
        </template>
      </UPopover>
    </span>
  </UTooltip>
</template>
