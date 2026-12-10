<script setup lang="ts">
// Effective configuration viewer (#1034): what each host is actually running
// with, as bound at boot — not as parsed from a compose file that may not match.
//
// Two processes, each grouped into its allow-listed sections. The Api's half is
// built live on every request (it can introspect its own container); the
// Ingestor's is a snapshot published to Mongo at its own boot, so its "as of" can
// legitimately be older than the page load without meaning anything is stale.
//
// The page answers "what runs differently from the default?" (#2728): a one-line
// summary on top, a badge only on values that are not the default, defaults in
// muted text, and a key search with a "Non-default only" switch.
//
// Read-only: this page has no write path, by design (see the issue's scope).
import type { EffectiveConfigurationProcessReadModel } from '#site-shared/contract/api'
import { formatDateTime, formatTimeAgo } from '~~/shared/utils/format'
import { configurationSummary, filterConfiguration, isNonDefault } from '~/utils/configuration-filter'
import { originLabel, originMeta } from '~/utils/configuration-origin'

const { data, pending, refreshing, error, refresh } = useEffectiveConfiguration()

const query = ref('')
const nonDefaultOnly = ref(false)

const processes = computed<EffectiveConfigurationProcessReadModel[]>(() => data.value?.processes ?? [])
const summary = computed(() => configurationSummary(processes.value))
const shown = computed(() => filterConfiguration(processes.value, { query: query.value, nonDefaultOnly: nonDefaultOnly.value }))
</script>

<template>
  <UDashboardPanel id="configuration">
    <template #header>
      <UDashboardNavbar title="Configuration" icon="i-lucide-settings">
        <template #leading>
          <UDashboardSidebarCollapse />
        </template>
        <template #right>
          <UButton
            icon="i-lucide-refresh-cw"
            color="neutral"
            variant="ghost"
            :loading="refreshing"
            aria-label="Refresh"
            @click="refresh()"
          />
        </template>
      </UDashboardNavbar>

      <UDashboardToolbar>
        <template #left>
          <UInput
            v-model="query"
            icon="i-lucide-search"
            placeholder="Filter keys…"
            aria-label="Filter configuration keys"
            class="w-64"
          />
          <USwitch v-model="nonDefaultOnly" label="Non-default only" />
        </template>
      </UDashboardToolbar>
    </template>

    <template #body>
      <FetchErrorAlert
        v-if="error"
        :error="error"
        title="Failed to load the effective configuration"
      />

      <div v-if="pending && processes.length === 0" class="space-y-6">
        <USkeleton class="h-24 w-full" />
        <USkeleton class="h-24 w-full" />
      </div>

      <p v-if="processes.length > 0" class="text-sm text-highlighted" data-testid="configuration-summary">
        {{ summary }}
      </p>

      <div v-for="process in shown" :key="process.processName">
        <div class="mb-3 flex flex-wrap items-center gap-2">
          <h2 class="text-lg font-semibold text-highlighted">
            {{ process.processName }}
          </h2>
          <UBadge color="neutral" variant="subtle" :label="process.environment" />
          <UBadge v-if="process.version" color="neutral" variant="outline" :label="process.version" />
          <span
            class="text-xs text-dimmed"
            :title="formatDateTime(process.capturedAtUtc)"
          >
            as of {{ formatTimeAgo(process.capturedAtUtc) }}
          </span>
        </div>

        <div class="grid grid-cols-1 gap-4 lg:grid-cols-2">
          <UCard v-for="section in process.sections" :key="section.name">
            <template #header>
              <PanelTitle :title="section.title" :info="section.description" />
            </template>

            <ul class="divide-y divide-default">
              <li
                v-for="value in section.values"
                :key="value.key"
                class="py-1.5 first:pt-0 last:pb-0"
              >
                <div class="flex items-center justify-between gap-3">
                  <span
                    class="min-w-0 truncate font-mono text-xs"
                    :class="isNonDefault(value) ? 'text-highlighted' : 'text-muted'"
                    :title="value.key"
                  >{{ value.name }}</span>
                  <span class="flex shrink-0 items-center gap-2 text-right">
                    <span
                      class="text-sm tabular-nums"
                      :class="isNonDefault(value) ? 'text-highlighted' : 'text-muted'"
                    >
                      {{ value.valueLabel ?? value.value ?? 'not set' }}
                    </span>
                    <span
                      v-if="value.valueLabel && value.value"
                      class="font-mono text-xs text-dimmed"
                    >({{ value.value }})</span>
                    <UBadge
                      v-if="value.origin !== 'default'"
                      :color="originMeta(value.origin).color"
                      variant="subtle"
                      size="sm"
                      :label="originLabel(value)"
                    />
                  </span>
                </div>
                <p
                  v-if="value.notice"
                  class="mt-1 flex items-center gap-1 text-xs text-warning"
                >
                  <UIcon name="i-lucide-triangle-alert" class="size-3.5 shrink-0" />
                  {{ value.notice }}
                </p>
              </li>
            </ul>
          </UCard>
        </div>
      </div>

      <p v-if="processes.length > 0 && shown.length === 0" class="text-sm text-muted">
        No option matches{{ query.trim() ? ` "${query.trim()}"` : '' }}{{ nonDefaultOnly ? ' among the non-default values' : '' }}.
      </p>

      <p v-if="!pending && processes.length === 0 && !error" class="text-sm text-muted">
        No process has published its configuration yet.
      </p>
    </template>
  </UDashboardPanel>
</template>
