/**
 * A release's signed update manifest (`latest.json` / `latest-beta.json`, written by `desktop-release.yml`), read
 * as JSON whatever the content type. GitHub serves release assets as `application/octet-stream`, which `$fetch`
 * hands back as a Blob, and a cached Blob serialises as `{}` — a manifest the updater rejects.
 */
export async function fetchUpdateManifest(url: string, fetcher: typeof fetch = fetch): Promise<Record<string, unknown>> {
  const response = await fetcher(url, { signal: AbortSignal.timeout(5000) })
  if (!response.ok) throw new Error(`Update manifest answered ${response.status}`)
  return await response.json() as Record<string, unknown>
}
