/**
 * What makes a game-entity icon a keyboard stop (#2726): the card it carries
 * (`GameTooltip/LazyTooltip.vue`) opens on focus, and the icon needs a name and a
 * visible focus to be one. Opt-in per call site: an icon inside a link, a row or a
 * tab that is itself the control must not become a second stop inside it.
 */
export function focusableIcon(focusable: boolean, name: string | null | undefined): Record<string, unknown> {
  if (!focusable) return {}
  return { 'tabindex': 0, 'role': 'button', 'aria-label': name ?? undefined }
}

/** The focused icon's outline, bound as `:class` so it merges with the caller's classes. */
export const FOCUSABLE_ICON_CLASS = 'outline-none focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary'
