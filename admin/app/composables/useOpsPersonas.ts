import type { PersonaHomonymDistinctRequest, PersonaHomonymMergeRequest } from '#site-shared/contract/api'

// The known-player decisions two queues send, the homonym groups and the channel
// conflicts: known players sharing a name without a common account, merged or marked
// as different people. Both throw a `FetchError`: 400 on a malformed body, 409 when
// one was merged or removed meanwhile.

/** `POST /api/ops/personas/homonyms/merge` — fold known players into the one kept. */
export function mergePersonaHomonyms(body: PersonaHomonymMergeRequest) {
  return opsCall('post', '/personas/homonyms/merge', { body })
}

/** `POST /api/ops/personas/homonyms/distinct` — mark known players as different people. */
export function markPersonaHomonymsDistinct(body: PersonaHomonymDistinctRequest) {
  return opsCall('post', '/personas/homonyms/distinct', { body })
}
