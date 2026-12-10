// Run state of the "Add in bulk" form on the Accounts hub's "Add mains" tab
// (split out of `AccountsSeed.vue`, #1436): the pasted list, its parse, and a
// "seed all" that POSTs the valid rows with limited concurrency, tracking
// per-row outcomes, progress and a summary. Parsing itself is in
// `utils/seed-bulk.ts`.
//
// Every seed spends Riot budget and fills the queue, so a run has brakes (#2728):
// at most `BULK_SEED_CAP` rows per run, a second click above
// `BULK_SEED_CONFIRM_ABOVE`, and a Stop that keeps the workers from pulling
// another row (requests already sent finish). Rows a run did not send stay
// pending, so the next click picks up where the last one ended.
import type { SeedRequestStatus } from '#site-shared/contract/api'
import type { TrackedRegion } from '~~/shared/utils/regions'
import type { BulkParsedRow, BulkPreviewRow, BulkRowOutcome } from '~/utils/seed-bulk'
import { useArmedConfirm } from '~/composables/useArmedConfirm'
import {
  BULK_PREVIEW_LIMIT,
  BULK_SEED_CAP,
  BULK_SEED_CONFIRM_ABOVE,
  parseBulkSeedLines,
  rowsToSeed,
  seedButtonLabel,
} from '~/utils/seed-bulk'

const CONCURRENCY = 3

interface RowResult { outcome: BulkRowOutcome, status: SeedRequestStatus | null, error: string | null }

/** `onFinished` runs once a "seed all" settles, so the caller can surface the new requests. */
export function useBulkSeed(onFinished: () => void) {
  const actionToast = useActionToast()

  const raw = ref('')
  const defaultRegion = ref<TrackedRegion>('EUW1')

  const parsedRows = computed<BulkParsedRow[]>(() => parseBulkSeedLines(raw.value, defaultRegion.value))
  const validRows = computed(() => parsedRows.value.filter(r => r.valid))
  const invalidCount = computed(() => parsedRows.value.length - validRows.value.length)

  // Outcomes keyed by row `key`, so they survive incidental re-parses and map
  // cleanly onto the preview. Reset whenever the set of valid rows changes.
  const outcomes = ref<Record<string, RowResult>>({})
  const running = ref(false)
  const doneCount = ref(0)
  /** Rows the current (or last) run set out to send. */
  const runSize = ref(0)
  /** Aborted by Stop; the workers check it before pulling the next row. */
  let controller: AbortController | null = null
  const stopping = ref(false)
  const stopped = ref(false)

  const remainingRows = computed(() => rowsToSeed(validRows.value, outcomes.value))
  const batchRows = computed(() => remainingRows.value.slice(0, BULK_SEED_CAP))

  // Only the first rows are drawn: a paste of thousands of lines would otherwise
  // render thousands of table rows, and the counts above already say how many.
  const previewOverflow = computed(() => Math.max(0, parsedRows.value.length - BULK_PREVIEW_LIMIT))
  const previewRows = computed<BulkPreviewRow[]>(() =>
    parsedRows.value.slice(0, BULK_PREVIEW_LIMIT).map((r) => {
      const o = outcomes.value[r.key]
      return {
        ...r,
        outcome: r.valid ? (o?.outcome ?? 'pending') : 'pending',
        status: o?.status ?? null,
        error: o?.error ?? r.reason,
      }
    }),
  )

  // Identity of the current valid set; when it changes we drop stale outcomes so
  // the summary/progress never describe a run against rows that no longer exist.
  const validSignature = computed(() => validRows.value.map(r => r.key).join('|'))
  watch(validSignature, () => {
    if (running.value) {
      return
    }
    outcomes.value = {}
    doneCount.value = 0
    stopped.value = false
  })

  // A confirmation armed for one list never carries over to an edited one.
  const confirmation = useArmedConfirm<'seed'>({ scope: validSignature })
  const armed = computed(() => confirmation.armed.value === 'seed')
  // While a run is out, the batch on the button is the one being sent, not the next.
  const seedLabel = computed(() => running.value ? `Seeding ${runSize.value}…` : seedButtonLabel({
    batch: batchRows.value.length,
    remaining: remainingRows.value.length,
    armed: armed.value,
  }))

  const okCount = computed(() =>
    Object.values(outcomes.value).filter(o => o.outcome === 'ok').length,
  )
  const duplicateCount = computed(() =>
    Object.values(outcomes.value).filter(o => o.outcome === 'duplicate').length,
  )
  const failedCount = computed(() =>
    Object.values(outcomes.value).filter(o => o.outcome === 'failed').length,
  )
  const hasRun = computed(() => okCount.value > 0 || duplicateCount.value > 0 || failedCount.value > 0)

  // Shared run summary, used by BOTH the completion toast and the persistent
  // result banner so they never disagree. A clean run created every row; otherwise
  // some were already seeded, failed, or were left unsent by a Stop.
  const summaryClean = computed(() => !stopped.value && failedCount.value === 0 && duplicateCount.value === 0)
  const summaryTitle = computed(() => {
    if (stopped.value) {
      return 'Import stopped'
    }
    if (failedCount.value > 0) {
      return 'Import finished with errors'
    }
    return duplicateCount.value > 0 ? 'Some accounts were already seeded' : 'All rows queued'
  })
  // Only the non-zero buckets, so an all-already-seeded run reads "3 already
  // seeded" rather than "0 queued · 3 already seeded".
  const summaryDescription = computed(() => {
    const parts: string[] = []
    if (okCount.value > 0) {
      parts.push(`${okCount.value} queued`)
    }
    if (duplicateCount.value > 0) {
      parts.push(`${duplicateCount.value} already seeded`)
    }
    if (failedCount.value > 0) {
      parts.push(`${failedCount.value} failed`)
    }
    const unsent = remainingRows.value.length - failedCount.value
    if (stopped.value && unsent > 0) {
      parts.push(`${unsent} not sent`)
    }
    return parts.join(' · ')
  })

  const progressPercent = computed(() => {
    const total = runSize.value
    return total === 0 ? 0 : Math.round((doneCount.value / total) * 100)
  })

  async function seedAll() {
    const rows = batchRows.value
    if (running.value || rows.length === 0) {
      return
    }
    if (!confirmation.press('seed', { confirm: rows.length > BULK_SEED_CONFIRM_ABOVE })) {
      return
    }

    running.value = true
    stopped.value = false
    doneCount.value = 0
    runSize.value = rows.length
    controller = new AbortController()
    const signal = controller.signal
    // Mark the batch "queued" (in-flight) so the table reads as pending work
    // immediately, then flip per-row as each request settles. Rows an earlier
    // run settled keep their outcome.
    const next: Record<string, RowResult> = { ...outcomes.value }
    for (const r of rows) {
      next[r.key] = { outcome: 'queued', status: null, error: null }
    }
    outcomes.value = next

    // Simple worker-pool: CONCURRENCY workers pull from a shared cursor so at most
    // N requests are in flight at once. Stop only ends the pulling.
    let cursor = 0
    async function worker() {
      while (cursor < rows.length && !signal.aborted) {
        const row = rows[cursor++]
        if (!row) {
          break
        }
        try {
          const res = await seedAccount({
            gameName: row.gameName,
            tagLine: row.tagLine,
            platformId: row.region,
          })
          // `created === false` means the backend returned an existing request
          // for this Riot ID + platform — already seeded, nothing new queued.
          outcomes.value[row.key] = {
            outcome: res.created ? 'ok' : 'duplicate',
            status: res.status,
            error: null,
          }
        }
        catch (err: unknown) {
          outcomes.value[row.key] = { outcome: 'failed', status: null, error: extractFetchError(err) }
        }
        finally {
          doneCount.value += 1
        }
      }
    }

    try {
      await Promise.all(
        Array.from({ length: Math.min(CONCURRENCY, rows.length) }, () => worker()),
      )
    }
    finally {
      // Rows a stopped run never pulled go back to pending, for the next run.
      outcomes.value = Object.fromEntries(
        Object.entries(outcomes.value).filter(([, result]) => result.outcome !== 'queued'),
      )
      stopped.value = signal.aborted
      controller = null
      stopping.value = false
      running.value = false
      confirmation.settle()
      // A toast, and legitimately so: a bulk run can finish while the operator is
      // reading another panel, and its outcome is otherwise only in the summary
      // alert further down the page (#1661).
      if (summaryClean.value) actionToast.success(summaryTitle.value, summaryDescription.value)
      else actionToast.warning(summaryTitle.value, summaryDescription.value)
      // Surface the newly-queued rows at the top of the queue list.
      onFinished()
    }
  }

  /** Stops pulling new rows; the requests already sent finish and are counted. */
  function stop() {
    if (!controller || controller.signal.aborted) {
      return
    }
    stopping.value = true
    controller.abort()
  }

  function clearAll() {
    if (running.value) {
      return
    }
    raw.value = ''
    outcomes.value = {}
    doneCount.value = 0
    stopped.value = false
  }

  return {
    raw,
    defaultRegion,
    parsedRows,
    validRows,
    invalidCount,
    previewRows,
    previewOverflow,
    remainingRows,
    batchRows,
    seedLabel,
    armed,
    running,
    stopping,
    runSize,
    doneCount,
    hasRun,
    summaryClean,
    summaryTitle,
    summaryDescription,
    progressPercent,
    seedAll,
    stop,
    clearAll,
  }
}
