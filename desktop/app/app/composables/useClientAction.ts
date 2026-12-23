import { useActionToast } from '#common/composables/useActionToast'

/** What a toast says. */
export interface ToastText {
  title: string
  description?: string
}

/** A refusal the player can act on — the shell's, or one found before asking it — told as a warning unless it says otherwise. */
export type Refusals<R extends string> = Partial<Record<R, ToastText & { failed?: true }>>

/** How long an action's button shows it went through. */
const DONE_FOR_MS = 2_500

/** The refusal word a failure carries: the shell rejects with the bare word, a refusal found here throws it as an `Error`. */
const refusalOf = (error: unknown) => (error instanceof Error ? error.message : String(error))

/**
 * One write into the League client on the player's click (the imports, the
 * kit's spells): one at a time, `done` for a moment once it went through, and
 * every outcome said in a toast — what it did, a known refusal in the player's
 * words, anything else as `failure` with the shell's own words.
 * An import that fails silently is worse than one that says why.
 */
export function useClientAction<A extends unknown[], R extends string = string>(
  write: (...args: A) => Promise<ToastText>,
  options: { failure: string, refusals?: Refusals<R> },
) {
  const toast = useActionToast()
  const pending = ref(false)
  const done = ref(false)
  let doneTimer: ReturnType<typeof setTimeout> | undefined

  async function run(...args: A) {
    if (pending.value) return
    pending.value = true
    try {
      const said = await write(...args)
      done.value = true
      clearTimeout(doneTimer)
      doneTimer = setTimeout(() => (done.value = false), DONE_FOR_MS)
      toast.success(said.title, said.description)
    }
    catch (error) {
      const reason = refusalOf(error)
      const refusal = options.refusals?.[reason as R]
      if (!refusal) toast.failure(options.failure, reason)
      else if (refusal.failed) toast.failure(refusal.title, refusal.description)
      else toast.warning(refusal.title, refusal.description)
    }
    finally {
      pending.value = false
    }
  }

  onScopeDispose(() => clearTimeout(doneTimer))

  return { pending, done, run }
}
