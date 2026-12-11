/** Nuxt UI badge/icon colour the admin panels paint statuses and severities with. */
export type BadgeColor = 'error' | 'warning' | 'info' | 'neutral' | 'success' | 'primary'

/**
 * How a status is dressed — one entry per value in a `{ color, icon, label }` table, bound
 * whole onto its badge (`<UBadge v-bind="meta(status)" />`) so the colour, the icon and the
 * word can never drift apart between two panels.
 */
export interface StatusMeta {
  color: BadgeColor
  icon: string
  /** The badge's word, when it is not the raw status itself. */
  label?: string
}
