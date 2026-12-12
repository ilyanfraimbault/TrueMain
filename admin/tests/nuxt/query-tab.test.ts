import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'

// The open tab lives in the route: the ⌘K palette moves the query of a page that is
// already open, and the tab must follow without the page being remounted.

const Tabs = defineComponent({
  setup() {
    const tab = useQueryTab('view', ['runs', 'riot-api', 'scrapers'] as const, 'runs', {
      otherQuery: (value, { run, ...rest }) => (value === 'runs' ? { ...rest, run } : rest),
    })
    return { tab }
  },
  render() {
    return h('p', this.tab)
  },
})

async function mountAt(query: Record<string, string>) {
  const wrapper = await mountSuspended(Tabs, { route: { path: '/', query } })
  return { router: useRouter(), wrapper }
}

describe('useQueryTab', () => {
  it('reads the tab from the query, and anything unknown as the fallback', async () => {
    expect((await mountAt({ view: 'scrapers' })).wrapper.text()).toBe('scrapers')
    expect((await mountAt({ view: 'nope' })).wrapper.text()).toBe('runs')
    expect((await mountAt({})).wrapper.text()).toBe('runs')
  })

  it('follows a query change made while the page is open', async () => {
    const { router, wrapper } = await mountAt({})
    await router.replace({ query: { view: 'riot-api' } })
    await nextTick()
    expect(wrapper.text()).toBe('riot-api')
  })

  it('writes the tab to the URL, keeps the fallback out of it, and lets a tab drop foreign keys', async () => {
    const { router, wrapper } = await mountAt({ run: '42', keep: 'yes' })
    wrapper.vm.tab = 'scrapers'
    await vi.waitFor(() => expect(router.currentRoute.value.query).toEqual({ keep: 'yes', view: 'scrapers' }))
    expect(wrapper.text()).toBe('scrapers')

    wrapper.vm.tab = 'runs'
    await vi.waitFor(() => expect(router.currentRoute.value.query).toEqual({ keep: 'yes' }))
  })
})
