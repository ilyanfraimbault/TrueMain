import { IDLE_LOADING, type LoadingView } from '~/types/loading'
import { useShellValue } from '~/composables/useShellValue'
import { shell, shellEvents } from '~/utils/shell'

/**
 * The loading screen's roster (#1753) as the shell reads it through the
 * player's own client: the ten players, then each one's form as its history
 * lands, and the board's status (`src-tauri/src/loading/`), followed from the
 * first caller's mount for the window's life.
 */
export function useLoadingPlayers() {
  const { value: view } = useShellValue<LoadingView>('loading-players', shellEvents.loadingPlayers, shell.loadingPlayers, () => IDLE_LOADING)
  return { view }
}
