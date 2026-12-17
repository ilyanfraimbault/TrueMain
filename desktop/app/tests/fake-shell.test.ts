import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { ref } from 'vue'
import { commands, events } from '~/generated/shell'
import { later, shellFor } from '~/utils/shell'
import { flush, stubReactivity, stubUseState } from './nuxt-stubs'

describe('later', () => {
  it('loads the object on the first call and forwards every call to it', async () => {
    const load = vi.fn(async () => ({ greet: (name: string) => `hello ${name}` }))
    const lazy = later(load)
    expect(load).not.toHaveBeenCalled()
    expect(await lazy.greet('Ahri')).toBe('hello Ahri')
    expect(await lazy.greet('Zed')).toBe('hello Zed')
  })
})

describe('shellFor', () => {
  it('is the generated bindings inside the app', () => {
    expect(shellFor(false)).toEqual({ shell: commands, shellEvents: events })
  })

  it('is the fake shell on the dev server, loaded on first use', async () => {
    const fake = shellFor(true)
    expect(await fake.shell.champSelectChoices()).toEqual({ writable: true, pickable: null, bannable: null })
    const stop = await fake.shellEvents.lcuState.listen(() => {})
    expect(typeof stop).toBe('function')
  })
})

describe('the app on the dev server', () => {
  beforeEach(() => {
    vi.resetModules()
    stubReactivity()
    vi.stubGlobal('onMounted', (run: () => unknown) => void run())
    stubUseState()
    vi.stubGlobal('useToast', () => ({ add: () => {} }))
    vi.stubGlobal('useRouter', () => ({ currentRoute: ref({ path: '/' }), push: vi.fn() }))
  })

  afterEach(() => {
    vi.doUnmock('~/utils/shell')
    vi.unstubAllGlobals()
  })

  it('serves the recordings\' files from the dev server, and leaves a console hook for the recap', async () => {
    vi.doMock('~/utils/shell', async () => {
      const actual = await vi.importActual<typeof import('~/utils/shell')>('~/utils/shell')
      return { ...actual, fakeShell: true, shell: { recordingSettings: async () => null, recordingStatus: async () => null, recordingLibrary: async () => null }, shellEvents: { recordingStatus: { listen: async () => () => {} }, recordingLibrary: { listen: async () => () => {} }, recordingRecap: { listen: async () => () => {} } } }
    })
    const { useRecordings } = await import('~/composables/useRecordings')
    const recordings = useRecordings()
    await flush()
    expect(recordings.fileSrc('/r/a.mp4')).toBe('/__dev/recording-file?path=%2Fr%2Fa.mp4')
    expect(typeof (window as unknown as Record<string, unknown>).__devRecordingRecap).toBe('function')
  })

  it('switches the state and the game to a scenario', async () => {
    const { useDevScenarios } = await import('~/composables/useDevScenarios')
    const dev = useDevScenarios()
    await dev.load()
    dev.select('in-game-early')
    expect(dev.state.value.screen).toBe('in-game')
    expect(dev.game.value).not.toBeNull()
    dev.select('nope')
    expect(dev.state.value.connected).toBe(false)
  })
})
