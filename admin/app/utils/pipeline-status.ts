// Badge presentation for the intake pipeline's two status enums, shared by every
// panel that shows one. Colors trace New → Validated and Pending →
// Ingested/Failed, and stay close to the Overview candidate-pipeline palette —
// so a status never looks like two different things on two pages.
import type { MainCandidateStatus, SeedRequestStatus } from '#site-shared/contract/api'
import type { StatusMeta } from '~~/shared/utils/badge-color'

/** The candidate statuses in pipeline order, New → Validated, as the API declares them. */
export { mainCandidateStatusValues as CANDIDATE_STATUSES } from '#site-shared/contract/api'

/** What a status the client does not know yet reads as: no verdict, never a success. */
const UNKNOWN_STATUS: StatusMeta = { color: 'neutral', icon: 'i-lucide-circle' }

export const CANDIDATE_STATUS_META: Record<MainCandidateStatus, StatusMeta> = {
  New: { color: 'neutral', icon: 'i-lucide-sparkles' },
  Scored: { color: 'info', icon: 'i-lucide-calculator' },
  Queued: { color: 'warning', icon: 'i-lucide-list-ordered' },
  Processing: { color: 'warning', icon: 'i-lucide-loader' },
  Validated: { color: 'success', icon: 'i-lucide-circle-check' },
}

export function candidateStatusMeta(status: MainCandidateStatus): StatusMeta {
  return CANDIDATE_STATUS_META[status] ?? UNKNOWN_STATUS
}

/** The seed-request statuses in lifecycle order, as the API declares them. */
export { seedRequestStatusValues as SEED_STATUSES } from '#site-shared/contract/api'

export const SEED_STATUS_META: Record<SeedRequestStatus, StatusMeta> = {
  Pending: { color: 'neutral', icon: 'i-lucide-clock' },
  Resolving: { color: 'info', icon: 'i-lucide-loader' },
  Ingested: { color: 'success', icon: 'i-lucide-circle-check' },
  Failed: { color: 'error', icon: 'i-lucide-circle-x' },
}

export function seedStatusMeta(status: SeedRequestStatus): StatusMeta {
  return SEED_STATUS_META[status] ?? UNKNOWN_STATUS
}
