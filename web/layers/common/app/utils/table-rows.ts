/**
 * Whole-row clicks for the list tables (#1734, #2729). A row is a mouse
 * convenience, not a control: the keyboard and the screen reader reach the
 * row's destination through the real link inside it (the champion's or the
 * player's name, marked `data-row-link`), so the row itself must not be a Tab
 * stop. `UTable` makes every row of a table with `@select` focusable
 * (`tabindex="0"`, no role, no name), so the tables do not pass `@select`:
 * they listen for clicks on the table and follow the clicked row's link.
 *
 * Returns that link's `href`, or `null` when the click landed on a control of
 * the row's own (a link, the follow star) or outside the body rows: the same
 * controls `UTable`'s own `@select` ignores.
 */
export function clickedRowLink(event: Event): string | null {
  const target = event.target
  if (!(target instanceof Element)) return null
  if (target.closest('a, button, input, label, select, textarea')) return null
  const row = target.closest('tbody > tr[data-slot="tr"]')
  return row?.querySelector('a[data-row-link]')?.getAttribute('href') ?? null
}

/**
 * A table's `@click` and `@auxclick`: opens the clicked row's link, in a new tab
 * on Ctrl / Cmd / middle click.
 */
export function openClickedRow(event: MouseEvent): void {
  if (event.type === 'auxclick' && event.button !== 1) return
  const href = clickedRowLink(event)
  if (href) void navigateTo(href, wantsNewTab(event) ? { open: { target: '_blank' } } : undefined)
}

/**
 * The look of a clickable body row, passed through the table's
 * `meta.class.tr`. The stock `data-selectable` hover only applies to `@select`
 * tables; `bg-accented` is the step above the table card's own fill.
 */
export const CLICKABLE_ROW_CLASS = 'cursor-pointer hover:bg-accented'

/** A click that asks for a new tab (Ctrl / Cmd / middle button) rather than in-place navigation. */
export function wantsNewTab(event: Event): boolean {
  return event instanceof MouseEvent && (event.metaKey || event.ctrlKey || event.button === 1)
}
