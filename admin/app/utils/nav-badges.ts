import type { BadgeProps, NavigationMenuItem } from '@nuxt/ui'
import type { NavSummaryReadModel } from '#site-shared/contract/api'
// Explicit import rather than the `~~` auto-import: this module is unit tested
// outside the Nuxt context (`tests/utils/nav-badges.test.ts`).
import { detectorStatusMeta } from '~~/shared/utils/detector-status'

/** A sidebar badge: Nuxt UI's own props plus the accessible name it is read by. */
export type NavBadge = BadgeProps & { 'aria-label': string, 'title': string }

/**
 * What the sidebar flags (#2294), by route: the Known players queue as one count
 * (open conflicts plus homonym groups — the page's tabs give the split), and
 * the verdict's icon on Health, in its colour, with its label as screen-reader text.
 *
 * Nothing at all for a summary that is missing — not fetched yet, or failed:
 * never a stale or invented count. Nothing for a zero, nor for a green verdict,
 * so a badge always means "look here". An `unknown` verdict gets its neutral icon
 * only when it was measured: with no recent evaluation held, the server says
 * `unknown` without having evaluated anything, and that is not a reading.
 */
export function navBadges(summary: NavSummaryReadModel | null | undefined): Record<string, NavBadge> {
  const badges: Record<string, NavBadge> = {}
  if (!summary) {
    return badges
  }

  const pending = summary.openConflicts + summary.homonymGroups
  if (pending > 0) {
    const text = `${count(summary.openConflicts, 'open conflict')}, ${count(summary.homonymGroups, 'homonym group')}`
    badges['/known-players'] = {
      'label': pending,
      'color': 'warning',
      'variant': 'subtle',
      'aria-label': text,
      'title': text,
    }
  }

  const measured = summary.healthStatus !== 'unknown' || summary.healthEvaluatedAtUtc !== null
  if (summary.healthStatus !== 'green' && measured) {
    const meta = detectorStatusMeta(summary.healthStatus)
    const text = `Pipeline health: ${meta.label.toLowerCase()}`
    // The verdict's own icon, not a bare dot (#2727): red and amber differ in shape
    // as well as colour, and the label is in the badge as text a screen reader reads
    // (an `aria-label` on the badge's plain `<span>` is not reliably announced).
    badges['/health'] = {
      'label': text,
      'icon': meta.icon,
      'color': meta.color,
      'variant': 'soft',
      'class': 'p-0 bg-transparent',
      'ui': { label: 'sr-only', leadingIcon: 'size-3.5' },
      'aria-label': text,
      'title': text,
    }
  }
  return badges
}

function count(n: number, noun: string): string {
  return `${n} ${noun}${n === 1 ? '' : 's'}`
}

/** The sidebar groups with each link's badge, if it has one. */
export function withNavBadges(
  groups: NavigationMenuItem[][],
  badges: Record<string, NavBadge>,
): NavigationMenuItem[][] {
  return groups.map(group => group.map((item) => {
    const badge = typeof item.to === 'string' ? badges[item.to] : undefined
    return badge ? { ...item, badge } : item
  }))
}
