import type { Ref } from 'vue'

type Shortcuts = Parameters<typeof defineShortcuts>[0]

/** What answers the keyboard over the rest of the page while it is open. */
const LAYERS = '[role="dialog"], [role="menu"], [role="listbox"]'
const CONTROLS = 'a[href], button, [role="button"]'

/**
 * A player's keys, live only while they are its to answer: `defineShortcuts`
 * cancels every key it knows, which would take Esc, the arrows or Space from a
 * dialog or a menu open over the player. The player inside the topmost dialog
 * keeps them all; on the page, Space stays the focused control's.
 */
export function usePlayerShortcuts(root: Ref<HTMLElement | null>, shortcuts: () => Shortcuts) {
  const mine = ref(true)
  function settle(event: KeyboardEvent) {
    const own = root.value?.closest(LAYERS) ?? null
    const topmost = [...document.querySelectorAll(LAYERS)].at(-1) ?? null
    const control = event.target instanceof Element ? event.target.closest(CONTROLS) : null
    mine.value = topmost === own
      && !(event.key === ' ' && !own && control && !root.value?.contains(control))
  }
  // Capturing on the window: settled before `defineShortcuts` hears the same key.
  onMounted(() => window.addEventListener('keydown', settle, { capture: true }))
  onBeforeUnmount(() => window.removeEventListener('keydown', settle, { capture: true }))
  defineShortcuts(computed(() => (mine.value ? toValue(shortcuts()) : {})))
}
