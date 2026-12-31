import type { LibraryItem } from '~/utils/recording-library'
import { countLabel } from '~/utils/recording-library'

/**
 * The Recordings page's selection mode: several full games or clips picked at once,
 * then deleted together behind one confirmation.
 */

/** What the shell needs to act on a card. */
export type LibraryRef = Pick<LibraryItem, 'kind' | 'id'>

/** A card's key: clips and full games are two namespaces of ids. */
export const selectionKey = (item: LibraryRef): string => `${item.kind}-${item.id}`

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

/** What deleting the selection does, for full games, clips or both. */
export function bulkDeleteText(items: Pick<LibraryItem, 'kind' | 'video'>[]): { title: string, description: string, label: string } {
  const games = items.filter(item => item.kind === 'game').length
  const clips = items.length - games
  const what = [games ? countLabel(games, 'full game') : '', clips ? countLabel(clips, 'clip') : ''].filter(Boolean).join(' and ')
  const published = items.some(item => item.kind === 'clip' && (item.video.kind === 'youtube' || item.video.kind === 'both'))

  const description = [
    'Their videos are removed from your disk.',
    games ? 'Clips saved from these games stay.' : '',
    published ? 'Clips published on YouTube stay on YouTube.' : '',
    'This cannot be undone.',
  ].filter(Boolean).join(' ')

  return { title: `Delete ${what}?`, description, label: `Delete ${countLabel(items.length, 'item')}` }
}

/** What the star does to the clips selected: favourite them, or — once every one of them is — the reverse. */
export function bulkFavouriteText(items: Pick<LibraryItem, 'favorite'>[]): { favorite: boolean, label: string } {
  const favorite = !items.length || items.some(item => !item.favorite)
  return { favorite, label: favorite ? 'Favourite' : 'Unfavourite' }
}

/**
 * Run `run` on every item, carrying on past a failure. Each shell command only
 * touches its own item's files, so they need not wait on one another. The ones
 * that failed come back, in order, with the first reason given.
 */
export async function runEach<T>(items: T[], run: (item: T) => Promise<unknown>): Promise<{ failed: T[], reason: string }> {
  const results = await Promise.allSettled(items.map(item => run(item)))
  const failed = items.filter((_, index) => results[index]?.status === 'rejected')
  const rejected = results.find((result): result is PromiseRejectedResult => result.status === 'rejected')
  return { failed, reason: rejected ? String(rejected.reason) : '' }
}
