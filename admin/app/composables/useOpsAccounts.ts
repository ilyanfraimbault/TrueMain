import type { SeedAccountRequest } from '#site-shared/contract/api'

/**
 * `POST /api/ops/accounts/seed` — queue a Riot ID for ingestion, from the single seed
 * form and the bulk import alike. Idempotent on the backend: re-posting the same
 * (gameName, tagLine, platformId) returns the existing pending request. Throws a
 * `FetchError` (e.g. 400 on bad input) the caller catches.
 */
export function seedAccount(body: SeedAccountRequest) {
  return opsCall('post', '/accounts/seed', { body })
}
