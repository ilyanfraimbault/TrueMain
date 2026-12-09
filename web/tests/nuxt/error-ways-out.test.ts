import { mountSuspended } from '@nuxt/test-utils/runtime'
import { describe, expect, it, vi } from 'vitest'
import { useRoute } from '#imports'
import { ChampionListEmpty, FetchErrorAlert, HomeTierlistPanel, HomeTruemainsPanel, MatchHistoryEmpty } from '#components'

/**
 * #2723: every failure or empty state carries its way out on the surface it
 * already uses — a Retry on the inline alert, the filter to drop on an empty
 * answer — and an outage never falls through to an empty state.
 */

const failure = new Error('boom')

function buttonLabels(wrapper: { findAll: (selector: string) => { text: () => string }[] }) {
  return wrapper.findAll('button').map(button => button.text()).filter(Boolean)
}

describe('FetchErrorAlert', () => {
  it('adds Retry first, then the caller\'s actions, and runs the retry on click', async () => {
    const onRetry = vi.fn()
    const remove = vi.fn()
    const wrapper = await mountSuspended(FetchErrorAlert, {
      props: { error: failure, title: 'Failed to load this champion', onRetry, actions: [{ label: 'Remove the opponent', onClick: remove }] },
    })

    expect(buttonLabels(wrapper)).toEqual(['Retry', 'Remove the opponent'])
    await wrapper.findAll('button')[0]!.trigger('click')
    expect(onRetry).toHaveBeenCalledOnce()
  })

  it('has no action when the caller offers none', async () => {
    const wrapper = await mountSuspended(FetchErrorAlert, { props: { error: failure, title: 'Failed' } })
    expect(wrapper.findAll('button')).toHaveLength(0)
  })
})

describe('home teasers', () => {
  it('shows the tier list\'s failure with Retry, not its empty state', async () => {
    const wrapper = await mountSuspended(HomeTierlistPanel, {
      props: { topRows: [], championsById: new Map(), error: failure },
    })

    expect(wrapper.text()).toContain('Failed to load the tier list')
    expect(wrapper.text()).not.toContain('No champion stats for this patch yet.')
    await wrapper.findAll('button').find(button => button.text() === 'Retry')!.trigger('click')
    expect(wrapper.emitted('retry')).toHaveLength(1)
  })

  it('keeps the empty state for a real empty answer', async () => {
    const wrapper = await mountSuspended(HomeTierlistPanel, { props: { topRows: [], championsById: new Map() } })
    expect(wrapper.text()).toContain('No champion stats for this patch yet.')
  })

  it('shows the leaderboard\'s failure with Retry, not its empty state', async () => {
    const wrapper = await mountSuspended(HomeTruemainsPanel, {
      props: { rows: [], championsById: new Map(), initialLoading: false, patch: null, error: failure },
    })

    expect(wrapper.text()).toContain('Failed to load the truemains')
    expect(wrapper.text()).not.toContain('No ranked truemains yet.')
    await wrapper.findAll('button').find(button => button.text() === 'Retry')!.trigger('click')
    expect(wrapper.emitted('retry')).toHaveLength(1)
  })
})

describe('ChampionListEmpty', () => {
  it('explains a champion off its lanes and offers to drop either filter', async () => {
    const wrapper = await mountSuspended(ChampionListEmpty, {
      props: { paginated: true },
      route: '/champions?position=TOP&championId=103&page=2',
    })

    expect(wrapper.text()).toContain('not listed on this lane')
    expect(buttonLabels(wrapper)).toEqual(['All lanes', 'Clear the champion'])

    await wrapper.findAll('button')[0]!.trigger('click')
    await vi.waitFor(() => expect(useRoute().query.position).toBeUndefined())
    expect(useRoute().query.championId).toBe('103')
    expect(useRoute().query.page).toBeUndefined()
  })

  it('stays a plain notice with no filter to drop', async () => {
    const wrapper = await mountSuspended(ChampionListEmpty, { route: '/champions/tierlist' })
    expect(wrapper.text()).toContain('No champions match these filters.')
    expect(wrapper.findAll('button')).toHaveLength(0)
  })
})

describe('MatchHistoryEmpty', () => {
  it('offers to clear the filters when the page can', async () => {
    const onClearFilters = vi.fn()
    const wrapper = await mountSuspended(MatchHistoryEmpty, { props: { filtered: true, onClearFilters } })

    expect(wrapper.text()).toContain('No tracked games for the selected filters.')
    await wrapper.findAll('button').find(button => button.text() === 'Clear filters')!.trigger('click')
    expect(onClearFilters).toHaveBeenCalledOnce()
  })

  it('keeps the advice without a way to act on it', async () => {
    const wrapper = await mountSuspended(MatchHistoryEmpty, { props: { filtered: true } })
    expect(wrapper.text()).toContain('try clearing them')
    expect(wrapper.findAll('button')).toHaveLength(0)
  })
})
