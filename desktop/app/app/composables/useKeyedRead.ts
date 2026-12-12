/**
 * Reads the app keeps for the session, one answer per key, shared by every
 * caller under `name`: a key is asked once — again only after a failure,
 * whose error is kept for the UI until the next ask. A caller that wants a
 * failure kept as an answer (a profile that cannot be read, left out) catches
 * it in `read`.
 */
export function useKeyedRead<T>(name: string) {
  const answers = useState<Record<string, T>>(`${name}-answers`, () => ({}))
  const pending = useState<Record<string, boolean>>(`${name}-pending`, () => ({}))
  const errors = useState<Record<string, string>>(`${name}-errors`, () => ({}))

  async function load(key: string, read: () => Promise<T>) {
    if (key in answers.value || pending.value[key]) return
    pending.value = { ...pending.value, [key]: true }
    const { [key]: _, ...others } = errors.value
    errors.value = others
    try {
      const answer = await read()
      answers.value = { ...answers.value, [key]: answer }
    }
    catch (cause) {
      errors.value = { ...errors.value, [key]: String(cause) }
    }
    finally {
      pending.value = { ...pending.value, [key]: false }
    }
  }

  /** The answer under `key`, `undefined` while it has not come back. */
  const answerOf = (key: string): T | undefined => answers.value[key]
  const isPending = (key: string) => !!pending.value[key]
  /** Why the last ask under `key` failed, `null` when it did not. */
  const errorOf = (key: string): string | null => errors.value[key] ?? null

  return { load, answerOf, isPending, errorOf }
}
