<script setup lang="ts">
import type { AlertProps, ButtonProps } from '@nuxt/ui'
import { describeFetchError } from '#common/utils/errors'

const props = defineProps<{
  /** Raw thrown error. Renders nothing when null/undefined, so callers need no `v-if`. */
  error?: unknown
  title: string
  /** Overrides the line derived from `error`. Reserved for a failure the app diagnoses itself. */
  description?: string
  /** Re-runs the failed request: adds the alert's Retry button. Left out, the alert has none. */
  onRetry?: () => unknown
  /** Further ways out, after Retry — undoing what most likely caused the failure (#2723). */
  actions?: AlertProps['actions']
  class?: string
}>()

const description = computed(() => props.description ?? describeFetchError(props.error))

// The way out sits on the alert itself, never on a second surface (#2723): a
// failed region that only says "failed" leaves the reader editing the URL.
const actions = computed<ButtonProps[]>(() => {
  const retry = props.onRetry
  const list = retry
    ? [{ label: 'Retry', icon: 'i-lucide-refresh-cw', color: 'neutral' as const, variant: 'outline' as const, onClick: () => { void retry() } }]
    : []
  return [...list, ...(props.actions ?? [])]
})
</script>

<template>
  <!--
    The inline surface of the error vocabulary: one *region* of a live page
    failed and the rest is still usable, so the notice sits where the missing
    content was and stays there. Deliberately not paired with a toast — a toast
    disappears, and the message a reader most needs to re-read is the one
    explaining why a panel is empty.

    Backend detail never reaches it: `describeFetchError` maps the status to the
    app's own copy. The admin portal's namesake is the same component for the
    opposite audience — it shows the ProblemDetails `detail` and the traceId,
    because an operator is expected to quote them.
  -->
  <UAlert
    v-if="error != null"
    color="error"
    variant="subtle"
    icon="i-lucide-triangle-alert"
    :title="title"
    :description="description"
    :actions="actions.length > 0 ? actions : undefined"
    :class="props.class"
  />
</template>
