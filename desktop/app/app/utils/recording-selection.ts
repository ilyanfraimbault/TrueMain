import type { LibraryItem } from '~/utils/recording-library'

/**
 * The Recordings page's selection mode (#2698): several cards picked at once,
 * then deleted together behind one confirmation.
 */

/** A card's key: clips and full games are two namespaces of ids. */
export const selectionKey = (item: Pick<LibraryItem, 'kind' | 'id'>): string => `${item.kind}-${item.id}`

/**
 * What is selected among what is shown, in the page's order. Only this is ever
 * counted or deleted: a filter that hides a card, or a refresh that drops it,
 * takes it out of the selection too.
 */
export function selectedItems<T extends Pick<LibraryItem, 'kind' | 'id'>>(shown: T[], selected: ReadonlySet<string>): T[] {
  return shown.filter(item => selected.has(selectionKey(item)))
}

/** The keys from `from` to `to`, both included, in the page's order: a Shift-click's range. */
export function rangeKeys(order: string[], from: string | null, to: string): string[] {
  const end = order.indexOf(to)
  if (end < 0) return []
  const start = from === null ? -1 : order.indexOf(from)
  if (start < 0) return [to]
  return order.slice(Math.min(start, end), Math.max(start, end) + 1)
}

const plural = (count: number, word: string) => `${count} ${word}${count === 1 ? '' : 's'}`

/** What deleting the selection does, true for any mix of full games and clips. */
export function bulkDeleteText(items: Pick<LibraryItem, 'kind' | 'video'>[]): { title: string, description: string, label: string } {
  const games = items.filter(item => item.kind === 'game').length
  const clips = items.length - games
  const what = [games ? plural(games, 'full game') : '', clips ? plural(clips, 'clip') : ''].filter(Boolean).join(' and ')
  const published = items.some(item => item.kind === 'clip' && (item.video.kind === 'youtube' || item.video.kind === 'both'))

  const description = [
    'Their videos are removed from your disk.',
    games ? 'Clips saved from these games stay unless they are selected too.' : '',
    published ? 'Clips published on YouTube stay on YouTube.' : '',
    'This cannot be undone.',
  ].filter(Boolean).join(' ')

  return { title: `Delete ${what}?`, description, label: `Delete ${plural(items.length, 'item')}` }
}

/**
 * Delete `items` one after the other with `remove`, carrying on past a failure.
 * The ones that failed come back, with the first reason given.
 */
export async function deleteEach<T>(items: T[], remove: (item: T) => Promise<unknown>): Promise<{ failed: T[], reason: string }> {
  const failed: T[] = []
  let reason = ''
  for (const item of items) {
    try {
      await remove(item)
    }
    catch (error) {
      failed.push(item)
      reason ||= String(error)
    }
  }
  return { failed, reason }
}
