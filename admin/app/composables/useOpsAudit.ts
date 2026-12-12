import type { OpsQueryOf } from './useOps'

// The operator-action trail of the ops API (#2288).

/** One target's history on demand (the known-player panel); the Audit page reads it with `useOps`. */
export function getAuditEvents(query: OpsQueryOf<'/audit-events'>) {
  return opsCall('get', '/audit-events', { query })
}
