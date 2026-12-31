import type {
  RecordingLibrary,
  RecordingSettings,
  RecordingSettingsView,
  RecordingStatus,
} from '~/types/recordings'
import type { Chord } from '~/types/overlay'
import { RECORDING_SCHEME } from '~/generated/shell'
import type { ShellAnswer, ShellCommand, ShellCommands } from '~/utils/shell'
import { fakeShell, shell, shellEvents } from '~/utils/shell'
import { oncePerWindow } from '~/composables/useShellValue'
import type { LibraryRef } from '~/utils/recording-selection'
import { runEach } from '~/utils/recording-selection'
import { useActionToast } from '#common/composables/useActionToast'

/** The shell's recording commands (`src-tauri/src/recording`). */
export type RecordingCommand = Extract<ShellCommand,
  | `recording${string}` | `clip${string}`
  | 'setRecordingSettings' | 'requestCapturePermission' | 'revealRecordingFile' | 'openYoutubeUpload'>

/**
 * Ask the shell to run one recording command.
 */
export async function recordingCall<K extends RecordingCommand>(command: K, ...args: Parameters<ShellCommands[K]>): Promise<ShellAnswer<K>> {
  return await (shell[command] as (...args: unknown[]) => Promise<ShellAnswer<K>>)(...args)
}

/** The shell's `convertFileSrc`, loaded once: a file on disk as a URL the webview may load. */
let convertFileSrc: ((path: string, protocol?: string) => string) | null = null

/** Settings writes, one after the other, and the latest one asked for. */
let settingsWrites: Promise<void> = Promise.resolve()
let settingsRequest = 0

/**
 * The player's recordings — full games and the clips cut from them — with the
 * recording settings and the capture status, as the shell reports them.
 *
 * Held for the session. The first caller (`app.vue`, which lives as long as
 * the window) subscribes to the shell's events: a library change reads the
 * library again, a status replaces the status, and a recap event opens the row
 * of the game that just stopped recording — only from the dashboard or the game
 * page, the pages the game's own navigation would have taken the player to,
 * never over a page they opened by hand (the game page's rule,
 * `decisions/desktop.md`).
 */
export function useRecordings() {
  const library = useState<RecordingLibrary | null>('recordings-library', () => null)
  const settings = useState<RecordingSettingsView | null>('recordings-settings', () => null)
  const status = useState<RecordingStatus | null>('recordings-status', () => null)
  const loadState = useState<'idle' | 'pending' | 'ready' | 'error'>('recordings-load', () => 'idle')
  const fileApiReady = useState<boolean>('recordings-file-api', () => false)
  const toast = useActionToast()
  const router = useRouter()

  async function refreshLibrary() {
    try {
      library.value = await recordingCall('recordingLibrary')
    }
    catch {
      // The status read says why (or that this shell has no recording at all).
    }
  }

  async function refreshStatus() {
    status.value = await recordingCall('recordingStatus')
  }

  /** Read everything once. A shell without the recording commands leaves the status `null`. */
  async function load() {
    if (loadState.value === 'pending') return
    loadState.value = 'pending'
    try {
      const [view, current] = await Promise.all([
        recordingCall('recordingSettings'),
        recordingCall('recordingStatus'),
      ])
      settings.value = view
      status.value = current
      await refreshLibrary()
      loadState.value = 'ready'
    }
    catch {
      loadState.value = 'error'
    }
  }

  function openRecap(id: string) {
    const path = router.currentRoute.value.path
    if (path === '/' || path === '/game') void router.push(`/recordings?recording=${encodeURIComponent(id)}`)
  }

  oncePerWindow('recordings', subscribe)

  async function subscribe() {
    if (fakeShell) {
      // No shell to send the recap event: the console stands in for it.
      (window as unknown as Record<string, unknown>).__devRecordingRecap = (id: string) => {
        void refreshLibrary()
        openRecap(id)
      }
    }
    else {
      const core = await import('@tauri-apps/api/core')
      convertFileSrc = core.convertFileSrc
      fileApiReady.value = true
    }

    await Promise.all([
      shellEvents.recordingStatus.listen(event => (status.value = event.payload)),
      shellEvents.recordingLibrary.listen(() => void refreshLibrary()),
      shellEvents.recordingRecap.listen((event) => {
        void refreshLibrary()
        openRecap(event.payload.id)
      }),
    ])

    // After subscribing, so nothing lands between the read and the listeners.
    await load()
  }

  /**
   * A file of the library as a URL: the shell's `recording` scheme — not Tauri's
   * asset protocol, whose short range answers lose a long game's picture —
   * or the dev server's stand-in.
   */
  function fileSrc(path: string | null): string | null {
    if (!path) return null
    if (fileApiReady.value && convertFileSrc) return convertFileSrc(path, RECORDING_SCHEME)
    if (fakeShell) return `/__dev/recording-file?path=${encodeURIComponent(path)}`
    return null
  }

  /**
   * Run a command that changes the library, then read the library again.
   * `undefined` is a failure, already shown in a toast as the shell words it.
   */
  async function mutate<T>(write: () => Promise<T>, failure: string): Promise<T | undefined> {
    try {
      const answer = await write()
      await refreshLibrary()
      return answer
    }
    catch (error) {
      toast.failure(failure, String(error))
      return undefined
    }
  }

  /** The editor's curve data; `null` when the game has none (or it does not read — the editor stands without it). */
  const getWinProbability = (id: string) =>
    recordingCall('recordingWinProbability', id).catch(() => null)
  /** The plays the shell proposes as clips; none when they do not read, the editor cuts without them. */
  const getReadyClips = (id: string) => recordingCall('recordingReadyClips', id).catch(() => [])
  /** Give a game kept before back to the disk budget. */
  const releaseGame = (id: string) => mutate(() => recordingCall('recordingRelease', id), 'The game could not be released')
  const deleteRecording = async (id: string) =>
    (await mutate(() => recordingCall('recordingDelete', id), 'The game could not be deleted')) !== undefined
  /** `replaces`: a saved clip of the same game this cut adjusts, deleted once the new one is written. */
  const saveClip = (recordingId: string, startMs: number, endMs: number, title: string, replaces?: string) =>
    mutate(() => recordingCall('clipSave', recordingId, startMs, endMs, title, replaces ?? null), 'The clip could not be saved')
  const checkMarkKey = (chord: Chord) => recordingCall('recordingCheckMarkKey', chord)
  const updateClip = (id: string, change: { title?: string, favorite?: boolean }) =>
    mutate(() => recordingCall('clipUpdate', id, change.title ?? null, change.favorite ?? null), 'The clip could not be updated')
  const deleteClip = async (id: string) =>
    (await mutate(() => recordingCall('clipDelete', id), 'The clip could not be deleted')) !== undefined

  /**
   * Run `run` on several full games and clips, then read the library
   * once. Failures — a game still being recorded — are told in
   * one toast and come back, so the page can keep them selected.
   */
  async function eachItem<T extends LibraryRef>(items: T[], run: (item: T) => Promise<unknown>, done: string): Promise<T[]> {
    const { failed, reason } = await runEach(items, run)
    await refreshLibrary()
    if (failed.length) {
      const title = failed.length === items.length ? `Nothing could be ${done}` : `${failed.length} of ${items.length} could not be ${done}`
      toast.failure(title, reason)
    }
    return failed
  }
  const deleteItems = <T extends LibraryRef>(items: T[]) => eachItem(items, item =>
    item.kind === 'clip' ? recordingCall('clipDelete', item.id) : recordingCall('recordingDelete', item.id), 'deleted')
  const favouriteItems = <T extends LibraryRef>(clips: T[], favorite: boolean) =>
    eachItem(clips, clip => recordingCall('clipUpdate', clip.id, null, favorite), 'updated')

  async function reveal(path: string) {
    try {
      await recordingCall('revealRecordingFile', path)
    }
    catch (error) {
      toast.failure('The file could not be shown', String(error))
    }
  }

  /**
   * Shown at once and written in order: two quick changes (a resolution, then a
   * frame rate) each build on the one before, and only the last answer — the
   * shell's clamped values — is kept.
   */
  function saveSettings(next: RecordingSettings) {
    if (settings.value) settings.value = { ...settings.value, settings: next }
    const request = ++settingsRequest
    settingsWrites = settingsWrites.then(async () => {
      try {
        const answer = await recordingCall('setRecordingSettings', next)
        if (request === settingsRequest) settings.value = answer
        await Promise.all([refreshLibrary(), refreshStatus()])
      }
      catch (error) {
        toast.failure('The settings could not be saved', String(error))
        if (request === settingsRequest) settings.value = await recordingCall('recordingSettings').catch(() => settings.value)
      }
    })
    return settingsWrites
  }

  async function requestPermission() {
    try {
      status.value = await recordingCall('requestCapturePermission')
    }
    catch (error) {
      toast.failure('Screen Recording could not be requested', String(error))
    }
  }

  /** Where "Watch" on a dashboard row goes: the game's row while something of it is left to watch, else nowhere. */
  function watchTarget(gameId: number): string | null {
    const { games = [], clips = [] } = library.value ?? {}
    return [...games, ...clips].some(entry => entry.gameId === gameId) ? `/recordings?game=${gameId}` : null
  }

  return {
    library,
    settings,
    status,
    loadState,
    load,
    refreshLibrary,
    fileSrc,
    getWinProbability,
    getReadyClips,
    releaseGame,
    deleteRecording,
    saveClip,
    checkMarkKey,
    updateClip,
    deleteClip,
    deleteItems,
    favouriteItems,
    reveal,
    saveSettings,
    requestPermission,
    watchTarget,
  }
}
