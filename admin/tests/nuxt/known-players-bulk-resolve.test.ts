import { mockNuxtImport } from '@nuxt/test-utils/runtime'
import type { PersonaConflictBulkCandidateReadModel, PersonaConflictBulkPreviewReadModel } from '#site-shared/contract/api'
import { mount } from '@vue/test-utils'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import KnownPlayersBulkResolve from '~/components/known-players/KnownPlayersBulkResolve.vue'
import { bulkMergeLine, bulkResolvedMessage, skipReasonLabel } from '~~/shared/utils/persona-conflict-bulk'
import { conflict } from '../known-players/fixtures'
import { flushOps, opsEndpoint, sentTo } from './ops-endpoint'

// The auto-imports each test stands in, forwarded to by `mockNuxtImport` below; an
// import no test stands in for keeps its real implementation.
const stubbed = vi.hoisted(() => new Map<string, (...args: never[]) => unknown>())
function stubImport(name: string, value: unknown) {
  stubbed.set(name, typeof value === 'function' ? value as (...args: never[]) => unknown : () => value)
}
mockNuxtImport('useActionToast', original => (...args: never[]) => (stubbed.get('useActionToast') ?? original as (...args: never[]) => unknown)(...args))
afterEach(() => {
  stubbed.clear()
})
const previewRoute = opsEndpoint('/personas/conflicts/bulk-resolve/preview')
const bulkRoute = opsEndpoint('/personas/conflicts/bulk-resolve')

const stub = (tag: string) => defineComponent({
  props: ['label', 'title'],
  setup(props, { slots, attrs }) {
    return () => h(tag, attrs, [String(props.label ?? props.title ?? ''), slots.body?.(), slots.default?.(), slots.footer?.()])
  },
})

const ui = {
  UModal: stub('div'),
  USelect: stub('span'),
  UBadge: stub('mark'),
  UButton: stub('button'),
  FetchErrorAlert: stub('aside'),
}

const evidence = { score: 20, sharedSocial: ['twitch', 'x'], sharedReferences: 0, differingSocial: [] }

function candidate(over: Partial<PersonaConflictBulkCandidateReadModel> = {}): PersonaConflictBulkCandidateReadModel {
  return { conflict: conflict({ evidence }), keep: 'owner', keptSlug: 'peng', mergedSlug: 'peng-dpm', ...over }
}

function preview(conflicts: PersonaConflictBulkCandidateReadModel[], eligible = conflicts.length): PersonaConflictBulkPreviewReadModel {
  return { minScore: 20, limit: 100, eligible, conflicts }
}


describe('persona-conflict-bulk', () => {
  it('names the merge from the side the preview keeps', () => {
    expect(bulkMergeLine(candidate())).toEqual({ merged: 'Peng (dpm)', kept: 'Peng' })
    expect(bulkMergeLine(candidate({ keep: 'claimant' }))).toEqual({ merged: 'Peng', kept: 'Peng (dpm)' })
  })

  it('words every skip reason and the toast', () => {
    expect(skipReasonLabel('differingChannel')).toBe('Now lists a differing channel')
    expect(skipReasonLabel('notOpen')).toContain('Already resolved')
    expect(skipReasonLabel('notFound')).toBe('No longer exists')
    expect(skipReasonLabel('belowFloor')).toBe('No longer reaches the floor')
    expect(skipReasonLabel('changed')).toContain('changed since the preview')
    expect(skipReasonLabel(null)).toBe('Skipped')

    const resolved = { id: 'c1', resolution: 'Merged' as const, holderSlug: 'peng', mergedSlug: 'peng-dpm', alsoResolved: 2 }
    expect(bulkResolvedMessage({ resolved: 1, skipped: 0, outcomes: [{ id: 'c1', status: 'resolved', reason: null, resolution: resolved }] }))
      .toEqual({ title: '1 conflict merged', description: '2 other conflicts settled with them.' })
    expect(bulkResolvedMessage({ resolved: 0, skipped: 2, outcomes: [] }))
      .toEqual({ title: '0 conflicts merged', description: '2 skipped: they changed since the preview.' })
    expect(bulkResolvedMessage({ resolved: 3, skipped: 0, outcomes: [] })).toEqual({ title: '3 conflicts merged', description: undefined })
  })
})

describe('KnownPlayersBulkResolve', () => {
  function setup(previewAnswer: PersonaConflictBulkPreviewReadModel | Error) {
    const toast = { success: vi.fn(), warning: vi.fn(), failure: vi.fn() }
    if (previewAnswer instanceof Error) {
      previewRoute.mockRejectedValue(previewAnswer)
    }
    else {
      previewRoute.mockResolvedValue(previewAnswer)
    }
    stubImport('useActionToast', () => toast)
    const wrapper = mount(KnownPlayersBulkResolve, { props: { open: true }, global: { stubs: ui } })
    return { wrapper, toast }
  }

  it('previews the batch, asks twice, sends exactly the previewed ids and shows the outcomes', async () => {
    const second = candidate({ conflict: conflict({ id: 'c2', evidence, account: { ...conflict().account, gameName: 'Other' } }) })
    bulkRoute.mockResolvedValue({
      resolved: 1,
      skipped: 1,
      outcomes: [
        { id: 'c1', status: 'resolved', reason: null, resolution: { id: 'c1', resolution: 'Merged', holderSlug: 'peng', mergedSlug: 'peng-dpm', alsoResolved: 0 } },
        { id: 'c2', status: 'skipped', reason: 'differingChannel', resolution: null },
      ],
    })
    const { wrapper, toast } = setup(preview([candidate(), second], 140))
    await flushOps()

    expect(previewRoute).toHaveBeenCalledWith(sentTo('/personas/conflicts/bulk-resolve/preview', { query: { minScore: '20' } }))
    expect(wrapper.findAll('[data-candidate]')).toHaveLength(2)
    expect(wrapper.find('[data-summary]').text()).toContain('140 conflicts qualify')
    expect(wrapper.find('[data-summary]').text()).toContain('first 2')
    expect(wrapper.text()).toContain('Merge Peng (dpm) into Peng')

    const confirm = wrapper.find('[data-action="bulk-confirm"]')
    expect(confirm.text()).toBe('Merge 2 conflicts')
    await confirm.trigger('click')
    expect(bulkRoute).not.toHaveBeenCalled()
    expect(wrapper.find('[data-action="bulk-confirm"]').text()).toBe('Confirm: merge 2 conflicts')

    await wrapper.find('[data-action="bulk-confirm"]').trigger('click')
    await flushOps()
    expect(bulkRoute).toHaveBeenCalledWith(sentTo('/personas/conflicts/bulk-resolve', { method: 'POST', body: { ids: ['c1', 'c2'], minScore: 20 } }))
    expect(toast.success).toHaveBeenCalledWith('1 conflict merged', '1 skipped: they changed since the preview.')
    expect(wrapper.emitted('resolved')).toHaveLength(1)
    const outcomes = wrapper.findAll('[data-outcome]')
    expect(outcomes.map(o => o.attributes('data-status'))).toEqual(['resolved', 'skipped'])
    expect(outcomes[0]!.text()).toContain('Merged into peng')
    expect(outcomes[1]!.text()).toContain('Now lists a differing channel')
    expect(wrapper.find('[data-action="bulk-confirm"]').exists()).toBe(false)
  })

  it('says so when nothing qualifies, and reports a failed bulk action', async () => {
    const empty = setup(preview([]))
    await flushOps()
    expect(empty.wrapper.find('[data-empty]').exists()).toBe(true)
    expect(empty.wrapper.find('[data-action="bulk-confirm"]').attributes('disabled')).toBeDefined()

    bulkRoute.mockRejectedValue({ data: { detail: 'minScore must be at least 10.' } })
    const failing = setup(preview([candidate()]))
    await flushOps()
    await failing.wrapper.find('[data-action="bulk-confirm"]').trigger('click')
    await failing.wrapper.find('[data-action="bulk-confirm"]').trigger('click')
    await flushOps()
    expect(failing.toast.failure).toHaveBeenCalledWith('Conflicts not resolved', 'minScore must be at least 10.')
    expect(failing.wrapper.emitted('resolved')).toBeUndefined()
  })

  it('sends the floor the preview on screen was asked for, never a superseded one (#2471)', async () => {
    const toast = { success: vi.fn(), warning: vi.fn(), failure: vi.fn() }
    let failFloor20!: (error: unknown) => void
    previewRoute.mockImplementation(({ query }) => query.minScore === '20'
      ? new Promise((_, reject) => {
          failFloor20 = reject
        })
      : { ...preview([candidate()]), minScore: Number(query.minScore) })
    bulkRoute.mockResolvedValue({ resolved: 1, skipped: 0, outcomes: [] })
    stubImport('useActionToast', () => toast)
    const wrapper = mount(KnownPlayersBulkResolve, { props: { open: true }, global: { stubs: ui } })

    // The operator moves the floor to 30 while the floor-20 preview is still loading…
    wrapper.findComponent(ui.USelect).vm.$emit('update:modelValue', 30)
    await flushOps()
    // …and the floor-20 request fails late: it must not blank the floor-30 preview.
    failFloor20(new Error('timeout'))
    await flushOps()
    expect(wrapper.find('aside').exists()).toBe(false)
    expect(wrapper.findAll('[data-candidate]')).toHaveLength(1)

    await wrapper.find('[data-action="bulk-confirm"]').trigger('click')
    await wrapper.find('[data-action="bulk-confirm"]').trigger('click')
    await flushOps()
    expect(bulkRoute).toHaveBeenCalledWith(sentTo('/personas/conflicts/bulk-resolve', { body: { ids: ['c1'], minScore: 30 } }))
  })

  it('shows a preview that failed to load', async () => {
    const { wrapper } = setup(new Error('boom'))
    await flushOps()
    expect(wrapper.find('aside').exists()).toBe(true)
    expect(wrapper.findAll('[data-candidate]')).toHaveLength(0)
  })
})
