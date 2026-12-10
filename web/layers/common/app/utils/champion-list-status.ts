import { formatCount } from '#shared/utils/counts'

/** The rows of a grouped list — the tier list's champions across its tiers. */
export function groupedEntryCount(groups: ReadonlyArray<{ entries: readonly unknown[] }>): number {
  return groups.reduce((sum, group) => sum + group.entries.length, 0)
}

/**
 * The status line of the champion lists (#2752): how many rows the filters
 * leave, and on the paginated directory which page is shown. Read aloud by a
 * screen reader each time a filter, sort or page change lands (a live region),
 * so it names the result rather than the action. Empty while nothing is known.
 */
export function championListStatus(options: {
  total: number | null
  page?: number
  pageSize?: number
}): string {
  const { total, page, pageSize } = options
  if (total === null) return ''
  if (total === 0) return 'No champions match these filters'
  const count = `${formatCount(total)} ${total === 1 ? 'champion' : 'champions'}`
  if (!page || !pageSize || total <= pageSize) return count
  return `${count} · page ${page} of ${Math.ceil(total / pageSize)}`
}
