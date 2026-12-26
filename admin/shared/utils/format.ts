// Pure formatting helpers shared across the admin dashboard. Kept under
// `shared/` so both the Nitro server layer and the client can import them.

const BYTE_UNITS = ['B', 'KB', 'MB', 'GB', 'TB', 'PB'] as const

/**
 * Humanize a raw byte count into a binary-prefixed string (KB/MB/GB/…).
 *
 * Uses 1024 as the base (KiB semantics) but the conventional KB/MB/GB labels,
 * matching how Postgres `pg_size_pretty`-style reporting is usually read by
 * operators. Returns `"0 B"` for zero/negative/non-finite input so an empty
 * stat never renders as `NaN`.
 */
export function humanizeBytes(bytes: number, digits = 1): string {
  if (!Number.isFinite(bytes) || bytes <= 0) {
    return '0 B'
  }

  const exponent = Math.min(
    Math.floor(Math.log(bytes) / Math.log(1024)),
    BYTE_UNITS.length - 1,
  )
  const value = bytes / 1024 ** exponent
  // Whole bytes never need a fractional part; larger units round to `digits`.
  const formatted = exponent === 0
    ? String(Math.round(value))
    : value.toFixed(digits)
  return `${formatted} ${BYTE_UNITS[exponent]}`
}

/**
 * Humanize a signed byte delta (`+1.2 MB`, `-3.5 GB`, `0 B`). A table that shrank
 * over a window — pruning, `VACUUM FULL`, `REINDEX` — has a negative growth that
 * {@link humanizeBytes} would clamp to `"0 B"`, reading as "flat" next to a
 * non-zero row delta.
 */
export function humanizeBytesDelta(bytes: number, digits = 1): string {
  const rounded = Number.isFinite(bytes) ? Math.round(bytes) : 0
  if (rounded === 0) {
    return '0 B'
  }
  return `${rounded > 0 ? '+' : '-'}${humanizeBytes(Math.abs(rounded), digits)}`
}

/**
 * Format an integer with locale grouping (e.g. 1234567 -> "1,234,567").
 * `null`/`undefined`/non-finite render as an em dash so absent metrics read as
 * "no data" rather than "0". Takes a `Date` too, so it serves as a chart axis
 * formatter, whose ticks are typed `number | Date`.
 */
export function formatNumber(value: number | Date | null | undefined): string {
  const number = value === null || value === undefined ? Number.NaN : Number(value)
  return Number.isFinite(number) ? number.toLocaleString('en-US') : '—'
}

/** `one` for a count of 1, `many` otherwise — the regular plural unless given. */
export function pluralize(count: number, one: string, many = `${one}s`): string {
  return count === 1 ? one : many
}

/** "1 match", "1,204 matches": the count, formatted, and its noun. */
export function formatCountOf(count: number, one: string, many = `${one}s`): string {
  return `${formatNumber(count)} ${pluralize(count, one, many)}`
}

/**
 * A count that may have been cut at a cap (a list total counted up to N):
 * `10,000+` when `capped`, so a lower bound never reads as the exact figure.
 */
export function formatCappedCount(value: number | null | undefined, capped: boolean): string {
  const formatted = formatNumber(value)
  return capped && formatted !== '—' ? `${formatted}+` : formatted
}

/**
 * Format an ISO datetime string as a compact, locale-aware date+time
 * (e.g. "Jun 9, 2026, 14:32"). `null`/empty renders as an em dash.
 */
export function formatDateTime(iso: string | null | undefined): string {
  if (!iso) {
    return '—'
  }
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) {
    return '—'
  }
  return date.toLocaleString('en-US', {
    year: 'numeric',
    month: 'short',
    day: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
    hour12: false,
  })
}

/**
 * Format an ISO date as a short day label (e.g. "Jun 9"), for chart axes where
 * the year is implied by the surrounding window. Locale is pinned to `en-US`:
 * the admin copy is English, and an implicit browser locale would reshape the
 * axis per operator. `null`/invalid renders as an em dash.
 */
export function formatDayLabel(iso: string | null | undefined): string {
  if (!iso) {
    return '—'
  }
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) {
    return '—'
  }
  return date.toLocaleDateString('en-US', { month: 'short', day: 'numeric' })
}

/**
 * Format an ISO datetime as a 24-hour clock time (e.g. "19:51"), for a span read
 * beside the day it starts on. Same pinned `en-US` locale as {@link formatDayLabel};
 * `h23` so midnight reads "00:05", never "24:05". `null`/invalid renders as an em dash.
 */
export function formatClock(iso: string | null | undefined): string {
  if (!iso) {
    return '—'
  }
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) {
    return '—'
  }
  return date.toLocaleTimeString('en-US', { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' })
}

/**
 * Format an ISO date as a full, year-qualified date (e.g. "Jun 9, 2026"), for
 * standalone dates that are not read against a chart's own window. Same pinned
 * `en-US` locale as {@link formatDayLabel}.
 */
export function formatDate(iso: string | null | undefined): string {
  if (!iso) {
    return '—'
  }
  const date = new Date(iso)
  if (Number.isNaN(date.getTime())) {
    return '—'
  }
  return date.toLocaleDateString('en-US', { year: 'numeric', month: 'short', day: 'numeric' })
}

/**
 * Humanize a duration in milliseconds (e.g. 1500 -> "1.5s", 90000 -> "1m 30s",
 * 259_200_000 -> "3d"). Sub-second durations render in ms; longer ones climb the
 * s / m / h / d ladder.
 *
 * Named `formatElapsed` rather than `formatDuration` because the web app exports a
 * `formatDuration` of its own meaning something else entirely — a `mm:ss` game clock.
 * One name with two contracts across two apps in one repo is a copy-paste away from a
 * wrong display that no type error catches.
 *
 * This is the portal's single duration ladder: `formatGapMagnitude` in
 * `pipeline-health.ts` delegates here, so a three-day span cannot read `72h` on one
 * page and `3d` on another.
 */
export function formatElapsed(ms: number | null | undefined): string {
  if (ms === null || ms === undefined || !Number.isFinite(ms) || ms < 0) {
    return '—'
  }
  if (ms < 1000) {
    return `${Math.round(ms)}ms`
  }
  // Round to the precision each tier actually prints *before* choosing the tier.
  // Picking the branch on the raw value while printing a rounded one would render
  // 59_999 ms as "60.0s" — a duration the next tier calls "1m".
  const tenthsOfSecond = Math.round(ms / 100)
  if (tenthsOfSecond < 600) {
    // One decimal of sub-second precision for short runs.
    return `${(tenthsOfSecond / 10).toFixed(1)}s`
  }
  const totalSeconds = Math.round(ms / 1000)
  const minutes = Math.floor(totalSeconds / 60)
  const seconds = totalSeconds % 60
  if (minutes < 60) {
    return seconds ? `${minutes}m ${seconds}s` : `${minutes}m`
  }
  const hours = Math.floor(minutes / 60)
  const remMinutes = minutes % 60
  if (hours < 24) {
    return remMinutes ? `${hours}h ${remMinutes}m` : `${hours}h`
  }
  // Days matter: an operator reading "72h" has to do the division before knowing
  // whether something has been stuck for an afternoon or for three days.
  const days = Math.floor(hours / 24)
  const remHours = hours % 24
  return remHours ? `${days}d ${remHours}h` : `${days}d`
}

/**
 * Label a Riot rate-limit window, given in whole seconds, the way Riot states it:
 * `1s`, `2m`, `1h`. Not {@link formatElapsed}: a window is the unit of a rate
 * (`20 / 1s`), not a span that elapsed, so it keeps the single largest unit that
 * divides it exactly — `1.0s` or `1m 30s` would misread as a measurement.
 */
export function formatWindowSeconds(seconds: number): string {
  if (seconds % 3600 === 0) {
    return `${seconds / 3600}h`
  }
  return seconds % 60 === 0 ? `${seconds / 60}m` : `${seconds}s`
}

/**
 * Format a 0-1 ratio as a percentage (0.1234 -> "12.3%").
 *
 * Takes the ratio rather than the already-scaled number because that is the shape
 * every rate on the wire has. Use it only for a value that really was measured —
 * `formatPercentOrDash` is the one that knows what to do when it wasn't.
 */
export function formatPercent(value: number, digits = 1): string {
  return `${(value * 100).toFixed(digits)}%`
}

/**
 * Percentage of a ratio the backend may not know, rendered as an em dash when it is
 * absent. "Not observed" and "observed at 0%" are different answers, and a fabricated
 * `0%` reads as the second one — the dashboard claiming a measurement it never made.
 * Non-finite input takes the same path: `NaN%` is not a reading either.
 */
export function formatPercentOrDash(value: number | null | undefined, digits = 1): string {
  return value === null || value === undefined || !Number.isFinite(value)
    ? '—'
    : formatPercent(value, digits)
}

/**
 * Compact relative-time label for an ISO timestamp (e.g. "3m ago", "2h ago",
 * "5d ago"). Sub-minute renders as "just now"; null/invalid as an em dash.
 * Freshness cue only — pair it with `formatDateTime` for the exact instant.
 */
export function formatTimeAgo(iso: string | null | undefined): string {
  if (!iso) {
    return '—'
  }
  const timestamp = new Date(iso).getTime()
  if (Number.isNaN(timestamp)) {
    return '—'
  }
  const elapsedMs = Date.now() - timestamp
  if (elapsedMs < 60_000) {
    return 'just now'
  }
  const minutes = Math.floor(elapsedMs / 60_000)
  if (minutes < 60) {
    return `${minutes}m ago`
  }
  const hours = Math.floor(minutes / 60)
  if (hours < 24) {
    return `${hours}h ago`
  }
  const days = Math.floor(hours / 24)
  return `${days}d ago`
}
