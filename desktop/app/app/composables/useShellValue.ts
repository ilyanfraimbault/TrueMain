import { follow } from '~/utils/shell'

interface ShellEvent<T> {
  listen: (handler: (event: { payload: T }) => void) => Promise<() => void>
}

/**
 * Run `start` once per window, from the first caller's mount, and keep what it
 * subscribes for the window's whole life: each webview is its own app, so
 * "once per window" is once per `useState`. Nothing is ever unsubscribed — a
 * page that unmounts must not take the window's subscription with it.
 */
export function oncePerWindow(key: string, start: () => Promise<unknown>) {
  const started = useState<boolean>(`${key}-subscribed`, () => false)
  if (started.value) return
  started.value = true
  onMounted(() => void start())
}

/**
 * A value the shell pushes, followed once per window (`oncePerWindow`): its
 * event, then its current value (`follow`). `ready` turns true once the
 * current value is in.
 */
export function useShellValue<T>(key: string, event: ShellEvent<T>, read: () => Promise<T>, initial: () => T) {
  const value = useState<T>(key, initial)
  const ready = useState<boolean>(`${key}-ready`, () => false)
  oncePerWindow(key, async () => {
    await follow(event, read, next => (value.value = next))
    ready.value = true
  })
  return { value, ready }
}
