import type { SeedAccountRequest } from '#site-shared/contract/api'

// Account, seed and main-candidate one-off reads (and the one seed write) of the ops
// API (`opsCall`, `useOps.ts`).

/**
 * `GET /api/ops/candidates/{id}` — one candidate's detail (pipeline fields,
 * ingested match count, linked seed request). A one-shot `opsCall` because the
 * slide-over loads it imperatively on row click / deep-link rather than watching
 * a key. Throws a `FetchError` on any non-2xx (including 404 for an unknown id);
 * callers must catch and inspect `statusCode === 404`.
 */
export function getCandidateDetail(id: string) {
  return opsCall('get', '/candidates/{id}', { path: { id } })
}

/**
 * `GET /api/ops/accounts/{nameTag}` — everything the pipeline knows about one
 * Riot ID (#1032). A one-shot `opsCall` because the explorer submits a search
 * imperatively rather than watching a reactive key.
 *
 * Unlike the other detail reads this one **never 404s**: an unknown Riot ID comes
 * back 200 in the `NeverDiscovered` state, so callers need no not-found branch.
 * It still throws a `FetchError` on 400 (malformed Riot ID, unknown region).
 */
export function getAccountExplorer(riotId: string, region?: string) {
  return opsCall('get', '/accounts/{nameTag}', { path: { nameTag: riotId }, query: region ? { region } : undefined })
}

/**
 * `GET /api/ops/accounts/seed/{id}` — a single seed request's current state.
 * A one-shot `opsCall` (not `useOps`) because callers poll it imperatively on
 * a timer until the status is terminal, rather than reactively watching a key.
 */
export function getSeedRequest(id: string) {
  return opsCall('get', '/accounts/seed/{id}', { path: { id } })
}

/**
 * `POST /api/ops/accounts/seed` — queue a Riot ID for ingestion. A mutation, so
 * it uses `opsCall` rather than `useOps`. Idempotent on the backend: re-posting
 * the same (gameName, tagLine, platformId) returns the existing pending request.
 * Throws an `FetchError` (e.g. 400 on bad input) the caller is expected to catch.
 */
export function seedAccount(body: SeedAccountRequest) {
  return opsCall('post', '/accounts/seed', { body })
}
