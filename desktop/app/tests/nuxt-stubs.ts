import { vi } from 'vitest'
import { computed, nextTick, reactive, readonly, ref, shallowRef, toRef, toValue, watch, type Ref } from 'vue'

/**
 * Stand-ins for the auto-imports Nuxt would provide: the suite runs without the
 * Nuxt runtime (`vitest.config.ts`), so the composables and components under
 * test find them as globals. Lifecycle hooks are not here: whether `onMounted`
 * runs at once, is held or is Vue's own differs from test to test.
 */

/** Stubs each entry as a global under its key. */
export function stubGlobals(globals: Record<string, unknown>) {
  for (const [name, value] of Object.entries(globals)) vi.stubGlobal(name, value)
}

/** Vue's reactivity auto-imports, as Vue itself exports them. */
export function stubReactivity() {
  stubGlobals({ ref, shallowRef, reactive, readonly, computed, watch, toRef, toValue, nextTick })
}

/**
 * Nuxt's `useState` as a fresh keyed store: a key's first read creates its ref
 * from the initialiser, later reads share it. Returns the store, for a test that
 * checks what a composable kept.
 */
export function stubUseState() {
  const states = new Map<string, Ref<unknown>>()
  vi.stubGlobal('useState', (key: string, init: () => unknown) => {
    if (!states.has(key)) states.set(key, ref(init()))
    return states.get(key)
  })
  return states
}

/** Lets every pending promise callback and zero-delay timer run. */
export const flush = () => new Promise(resolve => setTimeout(resolve, 0))
