import { flushPromises } from '@vue/test-utils'
import { mockNuxtImport, mountSuspended } from '@nuxt/test-utils/runtime'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import {
  DesktopLandingDownloadButtons,
  DesktopLandingFaq,
  DesktopLandingPlatformRows,
  DesktopLandingSection,
  UApp,
} from '#components'
import type { DesktopRelease } from '#shared/types/desktop'
import DownloadPage from '~/pages/download.vue'
import { useSceneBeats } from '~/composables/useLandingMotion'
import { useDesktopPlatform } from '~/composables/useDesktopPlatform'

// `/download`: the download call to action and rows, the questions, the
// section shell, the page as a whole, and the motion and platform composables
// the scenes and the buttons stand on.

const { apiFetch, toast } = vi.hoisted(() => ({ apiFetch: vi.fn(), toast: { success: vi.fn(), warning: vi.fn(), failure: vi.fn() } }))
mockNuxtImport('useApiFetch', () => () => apiFetch)
mockNuxtImport('useActionToast', () => () => toast)

const RELEASE: DesktopRelease = {
  channel: 'stable',
  version: '0.6.0',
  tag: 'desktop-v0.6.0',
  publishedAt: '2026-10-14T09:00:00Z',
  pageUrl: 'https://github.com/example/releases/tag/desktop-v0.6.0',
  installers: { mac: 'https://example.com/truemain.dmg', windows: 'https://example.com/truemain.exe' },
  manifestUrl: null,
}

beforeEach(() => {
  apiFetch.mockImplementation(async (path: string) => (path === '/desktop/release' ? RELEASE : []))
})

afterEach(() => {
  apiFetch.mockReset()
  toast.success.mockReset()
  toast.failure.mockReset()
  vi.unstubAllGlobals()
  vi.useRealTimers()
})

const buttons = (props: Partial<InstanceType<typeof DesktopLandingDownloadButtons>['$props']>) => mountSuspended(DesktopLandingDownloadButtons, {
  props: { release: RELEASE, pending: false, failed: false, platform: null, other: null, onPhone: false, ...props },
})

describe('LandingDownloadButtons', () => {
  it('offers both installers side by side before the platform is read', async () => {
    const wrapper = await buttons({})
    const links = wrapper.findAll('a')

    expect(links.map(link => link.attributes('href'))).toEqual(['/api/desktop/download/mac', '/api/desktop/download/windows'])
    expect(wrapper.text()).toContain('Free · Version 0.6.0 · 14 October 2026')
  })

  it('leads with the visitor\'s installer and offers the other beside it', async () => {
    const wrapper = await buttons({ platform: 'windows', other: 'mac' })
    const links = wrapper.findAll('a')

    expect(links[0]!.text()).toBe('Download for Windows')
    expect(links[1]!.text()).toBe('macOS')
  })

  it('says a preprod build reads preprod data', async () => {
    const wrapper = await buttons({ release: { ...RELEASE, channel: 'beta' } })

    expect(wrapper.text()).toContain('Test build: it reads this preprod\'s data')
  })

  it('offers a phone one action to send the page on, and the installers as plain links', async () => {
    const wrapper = await buttons({ release: { ...RELEASE, channel: 'beta' }, onPhone: true })
    const actions = wrapper.findAll('button')

    expect(actions.map(action => action.text())).toEqual(['Send this page to my computer'])
    expect(wrapper.findAll('a').map(link => [link.text(), link.attributes('href')])).toEqual([
      ['macOS', '/api/desktop/download/mac'],
      ['Windows', '/api/desktop/download/windows'],
    ])
    expect(wrapper.text()).not.toContain('Download for')
    expect(wrapper.text()).toContain('The app runs on a computer')
    expect(wrapper.text()).toContain('Test build: it reads this preprod\'s data')
  })

  it('lists only the installers a phone can be sent to', async () => {
    const wrapper = await buttons({ release: { ...RELEASE, installers: { windows: RELEASE.installers.windows } }, onPhone: true })

    expect(wrapper.findAll('a').map(link => link.text())).toEqual(['Windows'])
  })

  it('opens the share sheet with the page\'s link where the phone has one', async () => {
    const share = vi.fn(async () => { throw new DOMException('dismissed', 'AbortError') })
    vi.stubGlobal('navigator', { ...navigator, share })
    const wrapper = await buttons({ onPhone: true })

    await wrapper.find('button').trigger('click')
    await flushPromises()

    expect(share).toHaveBeenCalledWith({ title: 'TrueMain desktop app', url: `${window.location.origin}/download` })
    expect(toast.success).not.toHaveBeenCalled()
    expect(toast.failure).not.toHaveBeenCalled()
  })

  it('copies the link with a toast where there is no share sheet, and says so when the copy is refused', async () => {
    const writeText = vi.fn(async () => {})
    vi.stubGlobal('navigator', { userAgent: navigator.userAgent, clipboard: { writeText } })
    const wrapper = await buttons({ onPhone: true })

    await wrapper.find('button').trigger('click')
    await flushPromises()
    expect(writeText).toHaveBeenCalledWith(`${window.location.origin}/download`)
    expect(toast.success).toHaveBeenCalledWith('Link copied', 'Open it on your computer to download the app.')

    writeText.mockRejectedValue(new Error('denied'))
    Object.defineProperty(document, 'execCommand', { value: () => false, configurable: true })
    await wrapper.find('button').trigger('click')
    await flushPromises()
    expect(toast.failure).toHaveBeenCalledWith('Could not copy the link', expect.any(String))
  })

  it('warns when the releases cannot be read, and waits quietly while they load', async () => {
    expect((await buttons({ release: null, failed: true })).text()).toContain('The download is unavailable for a moment')
    expect((await buttons({ release: null, pending: true })).text()).toBe('')
  })

  it('shows a disabled "Coming soon" before the first release', async () => {
    const wrapper = await buttons({ release: null })

    expect(wrapper.text()).toContain('Coming soon')
    expect(wrapper.find('button').attributes('disabled')).toBeDefined()
  })
})

describe('LandingPlatformRows', () => {
  it('puts the visitor\'s platform first and marks it as this computer', async () => {
    const wrapper = await mountSuspended(DesktopLandingPlatformRows, { props: { release: RELEASE, platform: 'windows' } })
    const rows = wrapper.findAll('li')

    expect(rows[0]!.text()).toContain('Windows')
    expect(rows[0]!.text()).toContain('This computer')
    expect(rows[1]!.text()).not.toContain('This computer')
  })

  it('leads with macOS when the platform is unknown, and disables a missing installer', async () => {
    const wrapper = await mountSuspended(DesktopLandingPlatformRows, {
      props: { release: { ...RELEASE, installers: { mac: RELEASE.installers.mac } }, platform: null },
    })
    const rows = wrapper.findAll('li')

    expect(rows[0]!.text()).toContain('macOS')
    expect(wrapper.text()).not.toContain('This computer')
    expect(rows[1]!.find('[aria-disabled="true"], [disabled]').exists()).toBe(true)
  })
})

describe('LandingFaq', () => {
  it('asks the seven questions', async () => {
    const wrapper = await mountSuspended(DesktopLandingFaq)

    expect(wrapper.findAll('button')).toHaveLength(7)
    expect(wrapper.text()).toContain('Is it safe to use with Riot and Vanguard?')
  })
})

describe('LandingSection', () => {
  it('titles its moment plainly, with no eyebrow, and holds the scene under it', async () => {
    const wrapper = await mountSuspended(DesktopLandingSection, {
      props: { id: 'in-game', title: 'In game', lead: 'Right on the game.' },
      slots: { default: () => 'scene' },
    })

    expect(wrapper.attributes('id')).toBe('in-game')
    expect(wrapper.find('h2').text()).toBe('In game')
    expect(wrapper.find('.eyebrow').exists()).toBe(false)
    expect(wrapper.text()).toContain('scene')
  })
})

describe('the /download page', () => {
  it('lays out the moments, the download and the questions', async () => {
    vi.stubGlobal('IntersectionObserver', undefined)
    const wrapper = await mountSuspended(defineComponent({ setup: () => () => h(UApp, null, () => h(DownloadPage)) }))
    await flushPromises()

    for (const id of ['champion-select', 'in-game', 'recordings', 'download']) {
      expect(wrapper.find(`#${id}`).exists()).toBe(true)
    }
    expect(wrapper.find('h1').text()).toBe('TrueMain desktop app')
    expect(wrapper.find('.eyebrow').exists()).toBe(false)
    expect(wrapper.text()).toContain('Questions')
    expect(wrapper.text()).toContain('Version 0.6.0')
    // Through the site's fetcher, with a signal to cancel it by.
    expect(apiFetch).toHaveBeenCalledWith('/desktop/release', { signal: expect.any(AbortSignal) })
  })
})

/** A component running `useSceneBeats` over a four-beat timeline. */
function scene(beats: number[], options?: { loop?: boolean }) {
  let result!: ReturnType<typeof useSceneBeats>
  const component = defineComponent({
    setup() {
      const root = ref<HTMLElement | null>(null)
      result = useSceneBeats(root, beats, options)
      return () => h('div', { ref: root })
    },
  })
  return { component, beats: () => result }
}

/** The observers a scene opens: the middle band it starts in, and the whole screen it rewinds once it leaves. */
class FakeObserver {
  static stage: FakeObserver | null = null
  static screen: FakeObserver | null = null
  constructor(readonly callback: (entries: { isIntersecting: boolean }[]) => void, options?: { rootMargin?: string }) {
    if (options?.rootMargin?.includes('-')) FakeObserver.stage = this
    else FakeObserver.screen = this
  }

  observe() {}
  disconnect() {}
  emit(isIntersecting: boolean) {
    this.callback([{ isIntersecting }])
  }
}

function stubMotion(reduced: boolean) {
  vi.stubGlobal('IntersectionObserver', FakeObserver)
  vi.stubGlobal('matchMedia', (query: string) => ({ matches: reduced && query.includes('reduce'), addEventListener() {}, removeEventListener() {} }))
}

describe('useSceneBeats', () => {
  it('rewinds once mounted, starts in the middle of the screen, loops, and rewinds only once off screen', async () => {
    vi.useFakeTimers()
    stubMotion(false)
    const { component, beats } = scene([100, 100, 100])
    await mountSuspended(component)
    await nextTick()

    expect(beats().beat.value).toBe(0)
    // Its top edge peeking in does not start it.
    FakeObserver.screen!.emit(true)
    await nextTick()
    vi.advanceTimersByTime(500)
    expect(beats().beat.value).toBe(0)

    FakeObserver.stage!.emit(true)
    await nextTick()
    vi.advanceTimersByTime(100)
    expect(beats().beat.value).toBe(1)
    expect(beats().reached(1)).toBe(true)
    expect(beats().reached(2)).toBe(false)
    vi.advanceTimersByTime(200)
    expect(beats().beat.value).toBe(0)

    // Leaving the middle band keeps it playing; leaving the screen rewinds it.
    vi.advanceTimersByTime(100)
    FakeObserver.stage!.emit(false)
    await nextTick()
    expect(beats().beat.value).toBe(1)
    FakeObserver.screen!.emit(false)
    await nextTick()
    expect(beats().beat.value).toBe(0)
    vi.advanceTimersByTime(500)
    expect(beats().beat.value).toBe(0)
  })

  it('stops on its last beat when it does not loop', async () => {
    vi.useFakeTimers()
    stubMotion(false)
    const { component, beats } = scene([100, 100], { loop: false })
    await mountSuspended(component)
    await nextTick()
    FakeObserver.stage!.emit(true)
    await nextTick()

    vi.advanceTimersByTime(1000)
    expect(beats().beat.value).toBe(1)
  })

  it('holds the final state for a visitor who asked for less motion', async () => {
    vi.useFakeTimers()
    stubMotion(true)
    const { component, beats } = scene([100, 100, 100])
    await mountSuspended(component)
    await nextTick()
    FakeObserver.stage?.emit(true)
    await nextTick()
    vi.advanceTimersByTime(1000)

    expect(beats().playing.value).toBe(false)
    expect(beats().beat.value).toBe(2)
    expect(beats().reached(2)).toBe(true)
  })
})

describe('useDesktopPlatform', () => {
  function probe() {
    let result!: ReturnType<typeof useDesktopPlatform>
    const component = defineComponent({
      setup() {
        result = useDesktopPlatform()
        return () => h('div')
      },
    })
    return { component, platform: () => result }
  }

  function stubNavigator(userAgent: string, platform: string, maxTouchPoints = 0) {
    vi.stubGlobal('navigator', { userAgent, platform, maxTouchPoints })
  }

  it('reads a Mac and offers Windows as the other', async () => {
    stubNavigator('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', 'MacIntel')
    const { component, platform } = probe()
    await mountSuspended(component)

    expect(platform().platform.value).toBe('mac')
    expect(platform().other.value).toBe('windows')
  })

  it('reads Windows', async () => {
    stubNavigator('Mozilla/5.0 (Windows NT 10.0; Win64; x64)', 'Win32')
    const { component, platform } = probe()
    await mountSuspended(component)

    expect(platform().platform.value).toBe('windows')
    expect(platform().other.value).toBe('mac')
  })

  it('takes an iPad announcing itself as a Mac for a phone, and leaves Linux unread', async () => {
    stubNavigator('Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7)', 'MacIntel', 5)
    const ipad = probe()
    await mountSuspended(ipad.component)
    expect(ipad.platform().onPhone.value).toBe(true)
    expect(ipad.platform().platform.value).toBeNull()

    stubNavigator('Mozilla/5.0 (X11; Linux x86_64)', 'Linux x86_64')
    const linux = probe()
    await mountSuspended(linux.component)
    expect(linux.platform().platform.value).toBeNull()
    expect(linux.platform().other.value).toBeNull()
  })
})
