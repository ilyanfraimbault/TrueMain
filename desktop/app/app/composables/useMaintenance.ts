import { shell } from '~/utils/shell'
import { isMaintenance, isUnreachable } from '~/utils/shell-error'

/** The pace of the site's own maintenance page. */
const PROBE_EVERY_MS = 5_000
/** Probes in a row without any answer after which the connection is what is missing, not the site. */
const LOST_AFTER = 3

/** Whether TrueMain is being updated: true from the first read its edge refuses until one is answered again. */
const underway = ref(false)
let back: Promise<void> | null = null

/** Asks a read the API keeps in its cache until something other than the edge answers, or nothing does any more. */
async function probe() {
  let unanswered = 0
  while (unanswered < LOST_AFTER) {
    await new Promise(resolve => setTimeout(resolve, PROBE_EVERY_MS))
    try {
      await shell.apiGet('/champions/damage-profiles', [])
      return
    }
    catch (error) {
      if (!isMaintenance(error) && !isUnreachable(error)) return
      unanswered = isUnreachable(error) ? unanswered + 1 : 0
    }
  }
}

/** Resolves once TrueMain is back: one probe, whatever the number of reads waiting on it. */
export function untilBack(): Promise<void> {
  underway.value = true
  back ??= probe().finally(() => {
    underway.value = false
    back = null
  })
  return back
}

export function useMaintenance() {
  return { underway: readonly(underway) }
}
