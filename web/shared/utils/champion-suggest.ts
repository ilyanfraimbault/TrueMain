import type { ChampionSlugMap } from '../types/static-data'

/**
 * Champions whose slug is close to a segment that named none (#2723): the
 * unknown-champion page offers them, since a typo or an old shared link is the
 * common way to land there. Pure so the matching rule is pinned by a test.
 *
 * The segment is read the way a visitor types it — case and punctuation ignored
 * (`Master-Yi` reads as `masteryi`). A slug that starts with what they typed
 * (three characters or more) ranks first; otherwise the edit distance has to
 * stay within a third of the slug's length, so `zzz` suggests nothing rather
 * than three random champions.
 */
export interface ChampionSuggestion {
  championId: number
  slug: string
}

export function closeChampionSlugs(
  segment: string,
  slugs: ChampionSlugMap | null | undefined,
  limit = 3,
): ChampionSuggestion[] {
  const typed = segment.toLowerCase().replace(/[^a-z0-9]/g, '')
  if (!typed || !slugs) return []

  const scored: { suggestion: ChampionSuggestion, score: number }[] = []
  for (const [id, slug] of Object.entries(slugs)) {
    const championId = Number(id)
    if (!Number.isInteger(championId) || slug === typed) continue
    const distance = editDistance(typed, slug)
    const prefix = typed.length >= 3 && slug.startsWith(typed)
    if (!prefix && distance > Math.max(1, Math.floor(slug.length / 3))) continue
    scored.push({ suggestion: { championId, slug }, score: prefix ? 0 : distance })
  }

  return scored
    .sort((a, b) => a.score - b.score || a.suggestion.slug.localeCompare(b.suggestion.slug))
    .slice(0, limit)
    .map(entry => entry.suggestion)
}

/** Levenshtein distance, one row at a time. */
function editDistance(a: string, b: string): number {
  let previous = Array.from({ length: b.length + 1 }, (_, index) => index)
  for (let i = 1; i <= a.length; i++) {
    const current = [i]
    for (let j = 1; j <= b.length; j++) {
      const substitution = previous[j - 1]! + (a[i - 1] === b[j - 1] ? 0 : 1)
      current.push(Math.min(previous[j]! + 1, current[j - 1]! + 1, substitution))
    }
    previous = current
  }
  return previous[b.length]!
}
