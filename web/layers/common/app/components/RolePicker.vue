<script setup lang="ts">
import { POSITION_OPTIONS, type ChampionPosition } from '#shared/utils/positions'
import { getPositionIconUrl } from '#shared/utils/ddragon'
import { ANY_POSITION, positionFromRadio, rolePickerRadioItems } from '#common/utils/role-picker'

// Segmented picker: an "All positions" button followed by the five Riot
// positions. Same look-and-feel as the /champions filter strip so the
// leaderboard and the champion list feel like one app. Selected state
// uses `color="neutral" variant="soft"`: the brand accent stays on the page's
// primary controls, and a strip of six buttons is not one of them.
//
// `hideAll` drops the leading "All positions" button — used on the global
// champion page, where the API always returns data for a specific position, so
// "no filter" has no meaningful UI state.
//
// `exclude` removes one position from the strip. The synergies panel uses it
// for the champion's own lane: a team fields one player per lane, so offering
// it would be a button that can only ever return an empty list.
//
// `positions` makes it a multiple choice instead (the desktop kit's positions):
// each button toggles its position, kept in the strip's order, and
// there is no "All positions" button.
//
// A single choice is a `URadioGroup` drawn as the same strip: a screen
// reader hears "Position, radio group" and which lane is checked, and the strip
// is one Tab stop whose arrow keys move the choice — the radio pattern, from
// Reka rather than hand-rolled. A multiple choice stays a row of toggle buttons
// (`aria-pressed`), each its own stop, since several can be on at once.
//
// `label` names the group; `fill` spreads the lanes across the width below
// `sm`, the filter rows' phone layout.
//
// On a touch screen each lane is at least 44 px wide (`pointer-coarse:min-w-11`)
// and `touch-target` grows its tap height to 44 px without drawing it taller:
// the 30 px squares of the duel's strip were under the size a page's main
// control needs. The width is drawn rather than grown, because the lanes abut —
// a grown hit area would reach over the next lane. A mouse keeps the 30 px strip.
const props = withDefaults(defineProps<{
  position?: ChampionPosition | null
  positions?: ChampionPosition[] | null
  hideAll?: boolean
  exclude?: ChampionPosition | null
  label?: string
  fill?: boolean
}>(), { position: null, positions: null, hideAll: false, exclude: null, label: 'Position', fill: false })

const emit = defineEmits<{
  'update:position': [value: ChampionPosition | null]
  'update:positions': [value: ChampionPosition[]]
}>()

const multiple = computed(() => props.positions !== null)
const isOn = (value: ChampionPosition) => props.positions?.includes(value) ?? false

const options = computed(() =>
  POSITION_OPTIONS.filter(option => option.value !== props.exclude),
)

const radioItems = computed(() =>
  rolePickerRadioItems(options.value, props.hideAll ? null : getPositionIconUrl('fill')))
const radioValue = computed(() => props.position ?? (props.hideAll ? undefined : ANY_POSITION))

function toggle(value: ChampionPosition) {
  const chosen = isOn(value) ? props.positions!.filter(p => p !== value) : [...props.positions!, value]
  emit('update:positions', POSITION_OPTIONS.map(option => option.value).filter(p => chosen.includes(p)))
}
</script>

<template>
  <!-- Same surface as the USelect `outline` trigger (bg-default + accented
       inset ring) so the segmented control reads as one control among the
       filter selects instead of a bare transparent button strip. The radio
       itself is visually hidden (`indicator="hidden"`); its label, the lane's
       icon, is the visible segment and carries the toggle buttons' hover,
       checked fill and focus ring. -->
  <URadioGroup
    v-if="!multiple"
    :model-value="radioValue"
    :items="radioItems"
    :aria-label="label"
    orientation="horizontal"
    variant="table"
    indicator="hidden"
    color="neutral"
    class="inline-flex rounded-md bg-default ring ring-inset ring-accented"
    :class="{ 'max-sm:flex max-sm:w-full': fill }"
    :ui="{
      fieldset: fill ? 'max-sm:w-full' : '',
      item: [
        'touch-target cursor-pointer rounded-md border-0 p-1.5 transition-colors hover:bg-elevated',
        'justify-center pointer-coarse:min-w-11',
        'has-data-[state=checked]:bg-elevated focus-ring-within focus-ring-inset',
        fill ? 'max-sm:flex-1' : '',
      ].join(' '),
      wrapper: 'ms-0',
    }"
    @update:model-value="value => emit('update:position', positionFromRadio(value))"
  >
    <template #label="{ item }">
      <SkeletonImage
        :src="(item as { iconUrl: string }).iconUrl"
        transparent
        :alt="(item as { label: string }).label"
        :width="18"
        :height="18"
        class="size-[18px]"
      />
    </template>
  </URadioGroup>

  <UFieldGroup
    v-else
    size="md"
    role="group"
    :aria-label="label"
    class="rounded-md bg-default ring ring-inset ring-accented"
  >
    <UButton
      v-for="option in options"
      :key="option.value"
      :variant="isOn(option.value) ? 'soft' : 'ghost'"
      color="neutral"
      square
      class="touch-target justify-center pointer-coarse:min-w-11"
      :aria-label="option.label"
      :aria-pressed="isOn(option.value)"
      @click="toggle(option.value)"
    >
      <SkeletonImage
        :src="option.iconUrl"
        transparent
        :alt="option.label"
        :width="18"
        :height="18"
        class="size-[18px]"
      />
    </UButton>
  </UFieldGroup>
</template>
