<script setup lang="ts">
// Health cockpit (#1031) — the 30-second glance, backed by `GET /api/ops/pipeline-health`.
//
// Answering "is the pipeline healthy right now?" used to mean opening four pages: `/` for
// throughput, `/processes` for per-process status, `/data-quality` for the detector verdict
// and `/database` for the disk forecast. Each of those is right for its own depth; none is
// the glance. This page is the glance and *only* the glance — every tile links to the page
// that owns its detail, and nothing here is a measurement this page invented.
//
// The verdict is computed server-side, not here: thresholds are a domain decision, and a
// tile that judged a signal differently from the panel it links to would be lying.
import { detectorStatusMeta } from '~~/shared/utils/detector-status'
import { HIDDEN_VERDICT_REFRESH_MS, pageTitle } from '~/utils/page-title'
import { formatDateTime, formatElapsed, formatNumber, formatPercent, formatTimeAgo } from '~~/shared/utils/format'
import {
  championDataLagLabel,
  ingestionToAnalysisLabel,
  processStatusColor,
} from '~~/shared/utils/pipeline-health'

const { data: fetched, pending, refreshing, error, refresh } = usePipelineHealth()

// What the cockpit draws (#1427): the current payload, or the last good one when a refresh
// failed — Nuxt resets `data` on error, and a slow evaluation timing out at the proxy used to
// blank the verdict and every tile. The verdict carries its own evaluation time, printed
// below, so a kept payload says how old it is rather than passing for live.
const data = useLastGoodPayload(fetched, 'pipeline-health')

// What the alerter sent (#2292): its own fetch, so a failing read costs the panel only.
const { data: healthAlerts, pending: alertsPending, refresh: refreshAlerts } = useHealthAlerts()

// The cockpit is read as live — it is the "is it on fire right now" page — so it
// re-evaluates itself on a 30 s timer instead of waiting for a reload (#1411).
const {
  lastUpdatedAt,
  paused: livePaused,
  toggle: toggleLive,
  refreshNow,
} = useLiveRefresh([refresh, refreshAlerts], { hiddenEvery: HIDDEN_VERDICT_REFRESH_MS })

const verdict = computed(() => detectorStatusMeta(data.value?.status))
// The verdict in the tab title and favicon too (#2296), from this same payload.
useVerdictTitle(() => data.value?.status)
const signals = computed(() => data.value?.signals ?? [])
const processes = computed(() => data.value?.processes ?? [])
const rawData = computed(() => data.value?.rawData ?? null)
const gaps = computed(() => data.value?.gaps ?? null)

// Processes worth reading without a click: anything whose latest run did not succeed. A
// healthy pipeline collapses to a single line, so the section reads as a list of problems
// rather than ten rows of green.
// Riot API budget, informational (#1410). Read from the same `/ops/riot-usage`
// endpoint the Processes page's Riot API tab draws, over a fixed 24 h window.
//
// It does NOT participate in the verdict above, deliberately: the verdict is
// computed server-side by `PipelineHealthEvaluator`, and a tile that judged this
// signal here would be a second threshold able to disagree with the panel it
// links to. The #1031 rule stands — a tile links, it does not measure. Its own
// fetch, too, so a failing riot-usage call costs the tile and nothing else.
const { data: riotUsage, pending: riotPending } = useRiotUsage({ window: '24h' })
const riotErrorRate = computed(() =>
  riotUsage.value ? formatPercent(riotUsage.value.errorRate, 1) : null,
)
// The headroom estimate answers with `sufficientData: false` below 24 h of per-host
// rollup history — rendered as the sentence it is rather than as a zero. The figure is
// the binding host's (#1894), the same one the Riot API tab headlines: Riot meters each
// routing host apart, so no app-wide total exists to print.
const riotHeadroom = computed(() => riotUsage.value?.headroom ?? null)
const riotBindingHost = computed(() => {
  const headroom = riotHeadroom.value
  if (!headroom?.sufficientData || headroom.additionalAccountsHeadroom === null) {
    return null
  }
  return headroom.routes.find(route => route.route === headroom.bindingRoute) ?? null
})

const showAllProcesses = ref(false)
const troubledProcesses = computed(() =>
  processes.value.filter(process => process.status !== 'Success'),
)
const visibleProcesses = computed(() =>
  showAllProcesses.value ? processes.value : troubledProcesses.value,
)
</script>

<template>
  <UDashboardPanel id="health">
    <template #header>
      <UDashboardNavbar title="Health" icon="i-lucide-heart-pulse">
        <template #leading>
          <UDashboardSidebarCollapse />
        </template>
        <template #right>
          <LiveRefreshIndicator
            :last-updated-at="lastUpdatedAt"
            :paused="livePaused"
            @toggle="toggleLive"
          />
          <UButton
            icon="i-lucide-refresh-cw"
            color="neutral"
            variant="ghost"
            :loading="refreshing"
            aria-label="Refresh"
            @click="refreshNow()"
          />
        </template>
      </UDashboardNavbar>
    </template>

    <template #body>
      <FetchErrorAlert
        v-if="error"
        :error="error"
        :title="data
          ? 'Refresh failed — showing the last verdict, evaluated ' + formatTimeAgo(data.evaluatedAtUtc)
          : 'Failed to load pipeline health'"
        class="mb-6"
      />

      <!-- The verdict, first and alone. One sentence, its evaluation time stated: a
           cockpit that hides how old it is gets read as live. -->
      <USkeleton v-if="pending && !data" class="h-24 w-full mb-6" />
      <UCard v-else-if="data" class="mb-6">
        <div class="flex items-start gap-4">
          <UIcon :name="verdict.icon" class="size-8 shrink-0" :class="verdict.text" />
          <div class="min-w-0">
            <p class="text-xl font-semibold text-highlighted">
              {{ data.headline }}
            </p>
            <p class="mt-1 text-xs text-muted">
              {{ verdict.label }} · evaluated {{ formatTimeAgo(data.evaluatedAtUtc) }}
              <span class="text-dimmed">({{ formatDateTime(data.evaluatedAtUtc) }})</span>
            </p>
          </div>
        </div>
      </UCard>

      <!-- Signal tiles, worst first. Each one is a link; this page adds no detail. -->
      <div v-if="pending && !data" class="grid gap-4 sm:grid-cols-2 mb-6">
        <USkeleton v-for="index in 4" :key="index" class="h-28 w-full" />
      </div>
      <div v-else-if="signals.length > 0" class="grid gap-4 sm:grid-cols-2 mb-8">
        <NuxtLink
          v-for="signal in signals"
          :key="signal.key"
          :to="signal.detailPath"
          class="group rounded-lg focus-visible:outline-2 focus-visible:outline-primary"
        >
          <UCard
            class="h-full transition-colors group-hover:bg-elevated/50"
            :ui="{ body: 'h-full' }"
          >
            <div class="flex items-start gap-3">
              <!-- The verdict in shape and words, not only colour (#2727): each status has
                   its own icon, `unknown` included, and its label is read out with the title. -->
              <UIcon
                :name="detectorStatusMeta(signal.status).icon"
                class="mt-0.5 size-4 shrink-0"
                :class="detectorStatusMeta(signal.status).text"
                aria-hidden="true"
              />
              <div class="min-w-0 flex-1">
                <div class="flex items-center justify-between gap-2">
                  <p class="text-sm font-medium text-highlighted">
                    {{ signal.title }}
                    <span class="sr-only">: {{ detectorStatusMeta(signal.status).label }}.</span>
                  </p>
                  <UIcon
                    name="i-lucide-arrow-up-right"
                    class="size-4 shrink-0 text-dimmed group-hover:text-muted"
                  />
                </div>
                <!-- An unmeasured signal states why, in place. A zero here would read as
                     a pass, which is the failure mode this page exists to prevent. -->
                <p
                  class="mt-1 text-sm"
                  :class="signal.unknownReason ? 'text-dimmed italic' : 'text-muted'"
                >
                  {{ signal.unknownReason ?? signal.headline }}
                </p>
                <p class="mt-2 text-xs text-dimmed">
                  Details on {{ pageTitle(signal.detailPath) ?? signal.detailPath }}
                </p>
              </div>
            </div>
          </UCard>
        </NuxtLink>
      </div>

      <HealthAlertsPanel :alerts="healthAlerts ?? null" :pending="alertsPending" class="mb-8" />

      <!-- Riot API budget — informational, and labelled as such: it is a link to the
           Processes page's Riot API tab, not a signal the verdict above weighed. -->
      <NuxtLink
        to="/processes?view=riot-api"
        class="group block rounded-lg mb-8 focus-visible:outline-2 focus-visible:outline-primary"
      >
        <UCard class="transition-colors group-hover:bg-elevated/50">
          <div class="flex items-start gap-3">
            <UIcon name="i-lucide-gauge" class="mt-0.5 size-5 shrink-0 text-muted" />
            <div class="min-w-0 flex-1">
              <div class="flex items-center justify-between gap-2">
                <p class="text-sm font-medium text-highlighted">
                  Riot API budget
                  <span class="ml-1 text-xs font-normal text-dimmed">· informational, not part of the verdict</span>
                </p>
                <UIcon
                  name="i-lucide-arrow-up-right"
                  class="size-4 shrink-0 text-dimmed group-hover:text-muted"
                />
              </div>
              <USkeleton v-if="riotPending && !riotUsage" class="mt-2 h-5 w-64" />
              <p v-else-if="riotUsage" class="mt-1 text-sm text-muted tabular-nums">
                {{ riotErrorRate }} error rate over the last 24 h
                ({{ formatNumber(riotUsage.totalErrors) }} of
                {{ formatNumber(riotUsage.totalCalls) }} calls)
                <span v-if="riotHeadroom && riotBindingHost">
                  · ≈ {{ formatNumber(riotHeadroom.additionalAccountsHeadroom ?? 0) }} more accounts fit,
                  bound by <span class="font-mono">{{ riotBindingHost.route }}</span>
                  ({{ formatNumber(Math.round(riotBindingHost.spareCallsPerDay ?? 0)) }} spare calls/day)
                </span>
                <span v-else class="text-dimmed italic">
                  · headroom not measured yet
                </span>
              </p>
              <p v-else class="mt-1 text-sm text-dimmed italic">
                Riot usage could not be read.
              </p>
            </div>
          </div>
        </UCard>
      </NuxtLink>

      <!-- Per-process rollup: last run, last success, current failure streak. -->
      <section v-if="data" class="mb-8">
        <div class="flex items-center justify-between gap-2 mb-3">
          <h2 class="text-sm font-semibold text-highlighted uppercase">
            Processes
          </h2>
          <div class="flex items-center gap-2">
            <UButton
              v-if="troubledProcesses.length > 0 && !showAllProcesses"
              size="xs"
              color="neutral"
              variant="ghost"
              :label="`Show all ${processes.length}`"
              @click="void (showAllProcesses = true)"
            />
            <UButton
              v-else-if="showAllProcesses"
              size="xs"
              color="neutral"
              variant="ghost"
              label="Show only problems"
              @click="void (showAllProcesses = false)"
            />
            <UButton
              to="/processes"
              size="xs"
              color="neutral"
              variant="subtle"
              trailing-icon="i-lucide-arrow-up-right"
              label="Runs & iterations"
            />
          </div>
        </div>

        <p
          v-if="troubledProcesses.length === 0 && !showAllProcesses"
          class="text-sm text-muted"
        >
          All {{ processes.length }} processes last ran without failing.
          <UButton
            size="xs"
            color="neutral"
            variant="link"
            label="Show them"
            @click="void (showAllProcesses = true)"
          />
        </p>

        <ul v-else class="divide-y divide-default rounded-lg ring ring-default">
          <li
            v-for="process in visibleProcesses"
            :key="process.processName"
            class="flex flex-wrap items-center gap-x-4 gap-y-1 px-4 py-2.5"
          >
            <UBadge
              :color="processStatusColor(process.status ?? 'Missing')"
              variant="subtle"
              :label="process.status ?? 'Missing'"
              class="shrink-0"
            />
            <span class="text-sm text-highlighted font-medium grow min-w-0 truncate">
              {{ process.processName }}
            </span>
            <span class="text-xs text-muted tabular-nums">
              last run {{ process.lastStartedAtUtc ? formatTimeAgo(process.lastStartedAtUtc) : 'never' }}
            </span>
            <span class="text-xs tabular-nums" :class="process.lastSuccessAtUtc ? 'text-muted' : 'text-dimmed italic'">
              <!-- "Never succeeded" and "succeeded long ago" are different answers and must
                   not collapse into one dash. -->
              {{ process.lastSuccessAtUtc
                ? `last success ${formatTimeAgo(process.lastSuccessAtUtc)}`
                : 'never succeeded' }}
            </span>
            <span
              v-if="process.consecutiveFailures > 0"
              class="text-xs text-error tabular-nums"
            >
              {{ process.consecutiveFailures }} consecutive
              {{ process.consecutiveFailures === 1 ? 'failure' : 'failures' }}
            </span>
            <span v-if="process.durationMs > 0" class="text-xs text-dimmed tabular-nums">
              {{ formatElapsed(process.durationMs) }}
            </span>
          </li>
        </ul>
      </section>

      <!-- Per-region balance (#1153): informational, absent from an API older than it. -->
      <HealthRegionBalance
        v-if="data?.regionBalance"
        :balance="data.regionBalance"
        class="mb-8"
      />

      <!-- The raw measurements the signals were judged from, stated without a verdict. -->
      <section v-if="rawData || gaps" class="grid gap-4 lg:grid-cols-2">
        <HealthRawCorpus v-if="rawData" :raw-data="rawData" />

        <UCard v-if="gaps">
          <template #header>
            <p class="text-sm font-semibold text-highlighted">
              Pipeline gaps
            </p>
          </template>

          <dl class="space-y-4">
            <div>
              <dt class="text-xs text-muted uppercase">
                Ingestion → analysis
              </dt>
              <dd class="mt-0.5 text-sm text-highlighted">
                {{ ingestionToAnalysisLabel(gaps.matchIngestionToMainAnalysisMinutes) }}
              </dd>
              <p class="text-xs text-dimmed">
                Between the newest successful MatchIngestion and MainAnalysis runs.
              </p>
            </div>
            <div>
              <dt class="text-xs text-muted uppercase">
                Champion data
              </dt>
              <dd class="mt-0.5 text-sm text-highlighted">
                {{ championDataLagLabel(gaps.championDataLagMinutes) }}
              </dd>
              <p class="text-xs text-dimmed">
                Between the newest ingested match and the newest computed champion stats.
              </p>
            </div>
          </dl>
        </UCard>
      </section>
    </template>
  </UDashboardPanel>
</template>
