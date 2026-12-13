/** The site's URL of a known player's page, `/players/{slug}`. */
export function playerPath(slug: string): string {
  return `/players/${encodeURIComponent(slug)}`
}
