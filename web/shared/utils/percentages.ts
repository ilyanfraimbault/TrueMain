/**
 * Percentages: every 0..1 ratio the apps print goes through one of these (#2031,
 * whole numbers by default since #2552).
 */

/** A 0..1 ratio as a percentage string, at a fixed precision. */
export function formatPercentage(value: number, digits = 0): string {
  return `${(value * 100).toFixed(digits)}%`
}

/**
 * A 0..1 ratio as a percentage, with one extra decimal for the values the fixed
 * precision would flatten: under 1%, a whole-number percentage rounds to `0%`,
 * which reads as "never picked" rather than "rarely picked". Used where the long
 * tail is meaningful — the item tooltip's slot popularity, where a 0.4% item is
 * a real, if fringe, choice.
 *
 * `digits` is the precision above the threshold; below it, `digits + 1`. A
 * non-zero value that still rounds to zero at that precision prints as below its
 * smallest step (`<0.1%`), never as `0.0%` (#2724: the directory's pick rate).
 */
export function formatPercentageAdaptive(value: number, digits = 0): string {
  if (value * 100 >= 1) return formatPercentage(value, digits)

  const fine = digits + 1
  const step = 10 ** -fine
  if (value > 0 && value * 100 < step / 2) return `<${step.toFixed(fine)}%`
  return formatPercentage(value, fine)
}

/**
 * Percentage of a stat the backend may not know, rendered as an em dash when it
 * is null. Ban rate (#920) is the first of these: it is null for every patch
 * older than ban ingestion, and `formatPercentage(null)` would print `NaN%`.
 * "Not observed" and "observed at 0%" are genuinely different answers here, so
 * the dash is the honest rendering of the first.
 */
export function formatPercentageOrDash(value: number | null | undefined, digits = 0): string {
  return value === null || value === undefined ? '—' : formatPercentage(value, digits)
}
