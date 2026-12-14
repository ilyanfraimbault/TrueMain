import type { Ref } from 'vue'
import { useEventListener } from '@vueuse/core'

const ENTER_REPLAY_DELAY_MS = 50

/**
 * Keeps what is typed between a search palette's opening and its input taking
 * the focus. The palette is lazy, so on the first open its input only exists
 * once the chunk has loaded: until then the keys reach the trigger or the
 * dialog and are lost, and a later Enter acts on the unfiltered first row.
 *
 * Until an editable field of the open palette has the focus, printable keys are
 * appended to `term` (the palette's search term, so its input mounts with them)
 * and Backspace takes one off. An Enter typed last in that window is held and
 * replayed on the input once the list has rendered for the term, so it picks
 * the filtered row the user sees.
 */
export function usePaletteTypeAhead(open: Ref<boolean>, term: Ref<string>) {
  let inputReady = false
  let pendingEnter = false

  watch(open, (isOpen) => {
    if (isOpen) return
    inputReady = false
    pendingEnter = false
  })

  function isEditable(target: EventTarget | null): target is HTMLInputElement | HTMLTextAreaElement {
    return target instanceof HTMLInputElement || target instanceof HTMLTextAreaElement
  }

  // A field of the page (⌘K pressed while typing in it) keeps its own keys but
  // does not end the window: only the dialog's field does.
  const inDialog = (element: Element) => element.closest('[role="dialog"]') !== null

  function replayEnter(input: HTMLInputElement | HTMLTextAreaElement) {
    // The palette narrows its rows through a debounce, a 16 ms throttle and a
    // tick before it moves the highlight; the delay outlasts all three, on any
    // refresh rate (two frames would not at 144 Hz).
    setTimeout(() => {
      if (!open.value || document.activeElement !== input) return
      input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', bubbles: true, cancelable: true }))
    }, ENTER_REPLAY_DELAY_MS)
  }

  useEventListener(() => (import.meta.client ? document : null), 'focusin', (event: FocusEvent) => {
    if (!open.value || inputReady || !isEditable(event.target) || !inDialog(event.target)) return
    inputReady = true
    // Programmatic focus does not put the caret after the buffered term; the
    // next key must extend it, not land in front of it.
    const end = event.target.value.length
    event.target.setSelectionRange(end, end)
    if (pendingEnter) replayEnter(event.target)
    pendingEnter = false
  })

  useEventListener(() => (import.meta.client ? document : null), 'keydown', (event: KeyboardEvent) => {
    if (!open.value || inputReady) return
    if (isEditable(event.target)) {
      inputReady = inDialog(event.target)
      return
    }
    if (event.isComposing || event.ctrlKey || event.metaKey || event.altKey) return
    if (event.key.length === 1) term.value += event.key
    else if (event.key === 'Backspace') term.value = term.value.slice(0, -1)
    else if (event.key !== 'Enter') return
    // An Enter only stands if nothing was typed after it.
    pendingEnter = event.key === 'Enter' && term.value.trim() !== ''
    // Also keeps the key off the focused trigger: Enter or Space would click it again.
    event.preventDefault()
  }, { capture: true })
}
