import { registerEndpoint } from '@nuxt/test-utils/runtime'
import { flushPromises } from '@vue/test-utils'
import type { H3Event } from 'h3'
import { getQuery, readBody, setResponseStatus } from 'h3'
import { afterEach, expect, vi } from 'vitest'

/** One request an ops route received: its method, the ops path it was sent to, its query and body. */
export interface OpsRequest {
  method: string
  path: string
  query: Record<string, unknown>
  body: unknown
}

/** Matches a request sent to the ops path `path`, with the parts of it `request` names. */
export function sentTo(path: string, request: Partial<Omit<OpsRequest, 'path'>> = {}) {
  return expect.objectContaining({ path, ...request })
}

// Requests the routes below are answering, and how many started or ended so far.
let inFlight = 0
let activity = 0

/**
 * Answers the ops routes `paths` (as `opsCall` names them, without `/api/ops`) in the
 * running app, so a component reaches them through the real ops client. The returned
 * mock is what each request gets back: set it like any mock, assert on the requests
 * it was called with. A rejection carrying `data`, the shape the backend's refusals
 * take on the client, answers 409 with that body; any other rejection answers 500.
 * Reset after each test.
 */
export function opsEndpoint(...paths: string[]) {
  const answer = vi.fn<(request: OpsRequest) => unknown>()
  for (const path of paths) {
    registerEndpoint(`/api/ops${path}`, async (event: H3Event) => {
      inFlight++
      activity++
      const method = event.method
      try {
        const body = method === 'GET' ? undefined : await readBody(event)
        return await answer({ method, path, query: getQuery(event), body })
      }
      catch (error) {
        const refusal = (error as { data?: unknown }).data
        setResponseStatus(event, refusal ? 409 : 500)
        return refusal ?? {}
      }
      finally {
        inFlight--
        activity++
      }
    })
  }
  afterEach(() => {
    answer.mockReset()
  })
  return answer
}

/**
 * Settles the app after the requests an action sent: flushes until no route is answering
 * and none started or ended over the last flush, since the client reads an answer a
 * task after the route hands it back, and that answer may send the next request. Gives
 * up after a bounded number of flushes, for an answer a test holds back on purpose.
 */
export async function flushOps() {
  let seen = -1
  for (let i = 0; i < 20; i++) {
    await flushPromises()
    if (inFlight === 0 && activity === seen) {
      return
    }
    seen = activity
  }
}
