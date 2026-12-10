<script setup lang="ts">
/**
 * The definition of a header or a stat label, behind a small info button (#2726).
 * It replaces a native `title`, which only a mouse ever opened: a click, a tap or
 * Enter opens it, focus moves into it (so a link inside is reachable), Escape or a
 * click outside closes it. The text is also the button's description, so a screen
 * reader hears it without opening anything.
 *
 * A caption under the figure stays the better answer where the row has room
 * (#1494); this is for the 10 px column headers and stat labels that have none.
 */
const props = defineProps<{
  /** What it explains, for the button's name: "About {subject}". */
  subject: string
  /** The definition, when the default slot is not used. Always the screen-reader description. */
  text: string
}>()

const descriptionId = useId()
</script>

<template>
  <span class="inline-flex shrink-0 normal-case tracking-normal">
    <UPopover
      :content="{ side: 'top', sideOffset: 6, collisionPadding: 8 }"
      :ui="{ content: 'max-w-72 px-3 py-2 text-xs font-normal leading-relaxed text-default' }"
    >
      <!-- The ::before widens the tap target past the 16 px glyph. -->
      <button
        type="button"
        class="relative inline-flex size-4 items-center justify-center rounded-full text-dimmed outline-none transition-colors before:absolute before:-inset-2 before:content-[''] hover:text-default focus-visible:ring-2 focus-visible:ring-primary/50 data-[state=open]:text-default"
        :aria-label="`About ${props.subject}`"
        :aria-describedby="descriptionId"
      >
        <UIcon
          name="i-lucide-info"
          class="size-3"
        />
      </button>
      <template #content>
        <slot>
          {{ text }}
        </slot>
      </template>
    </UPopover>
    <span
      :id="descriptionId"
      class="sr-only"
    >{{ text }}</span>
  </span>
</template>
