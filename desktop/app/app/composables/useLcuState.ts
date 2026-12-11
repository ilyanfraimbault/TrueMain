import type { AppState, Screen } from '~/types/lcu'
import { EMPTY_STATE } from '~/types/lcu'
import { useShellValue } from '~/composables/useShellValue'
import { shell, shellEvents } from '~/utils/shell'

/**
 * Whether the shell is hosting us, rather than a plain browser.
 *
 * The test is on `__TAURI_INTERNALS__` rather than a try/catch around the
 * first call, so a genuine failure inside Tauri still surfaces instead of
 * looking like "not running under Tauri".
 */
export function insideTauri() {
  return typeof window !== 'undefined' && '__TAURI_INTERNALS__' in window
}

/**
 * The app's state, pushed from Rust.
 *
 * Runs in a plain browser too: on `npm run dev` the fake shell answers with a
 * dev scenario (`dev-shell/`), which is how the UI is worked on without League
 * installed.
 */
export function useLcuState() {
  // Every component that reads the state calls this; the first one — `app.vue`
  // — subscribes, for the window's life.
  const { value: state, ready } = useShellValue<AppState>('lcu-state', shellEvents.lcuState, shell.currentState, () => ({ ...EMPTY_STATE }))

  /** Which screen to show, by the shell's navigation rule (`AppState::screen`). */
  const screen = computed<Screen>(() => state.value.screen)

  return { state, screen, ready }
}
