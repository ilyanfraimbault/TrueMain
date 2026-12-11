// Wording of a run's baseline (#2298): how far a value sits from the median of the
// recent successful runs of its process and mode. The thresholds live in the API
// (`ProcessRunBaselinePolicy`); the admin only reads `flagged`.
import type { ProcessRunBaselineReadModel, ProcessRunMetricBaselineReadModel } from '#site-shared/contract/api'
import { formatNumber } from './format'

/** `+180%` / `−60%`, rounded to the percent; an em dash when the gap is undefined. */
export function formatDeviation(deviation: number | null): string {
  if (deviation === null) {
    return '—'
  }
  const percent = Math.round(deviation * 100)
  if (percent > 0) {
    return `+${formatNumber(percent)}%`
  }
  return percent < 0 ? `−${formatNumber(Math.abs(percent))}%` : '0%'
}

/** The flagged metric, or null — the only case a badge is drawn. */
export function flaggedMetric(metric: ProcessRunMetricBaselineReadModel | null | undefined): ProcessRunMetricBaselineReadModel | null {
  return metric?.flagged ? metric : null
}

/** The names of the summary counters that crossed a threshold, in summary order. */
export function flaggedCounters(baseline: ProcessRunBaselineReadModel | null | undefined): string[] {
  if (!baseline) {
    return []
  }
  return Object.entries(baseline.counters)
    .filter(([, metric]) => metric.flagged)
    .map(([name]) => name)
}
