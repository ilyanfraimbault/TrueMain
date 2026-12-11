import { mockNuxtImport } from '@nuxt/test-utils/runtime'
import { flushPromises, mount } from '@vue/test-utils'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h, ref } from 'vue'
import KnownPlayersConflictActions from '~/components/known-players/KnownPlayersConflictActions.vue'
import KnownPlayersConflictList from '~/components/known-players/KnownPlayersConflictList.vue'
import KnownPlayersConflicts from '~/components/known-players/KnownPlayersConflicts.vue'
import KnownPlayersConflictCompare from '~/components/known-players/KnownPlayersConflictCompare.vue'
import { conflict, persona } from '../known-players/fixtures'

// The auto-imports each test stands in, forwarded to by `mockNuxtImport` below; an
// import no test stands in for keeps its real implementation.
const stubbed = vi.hoisted(() => new Map<string, (...args: never[]) => unknown>())
function stubImport(name: string, value: unknown) {
  stubbed.set(name, typeof value === 'function' ? value as (...args: never[]) => unknown : () => value)
}
mockNuxtImport('getPersonaConflict', original => (...args: never[]) => (stubbed.get('getPersonaConflict') ?? original as (...args: never[]) => unknown)(...args))
mockNuxtImport('refDebounced', original => (...args: never[]) => (stubbed.get('refDebounced') ?? original as (...args: never[]) => unknown)(...args))
mockNuxtImport('resolvePersonaConflict', original => (...args: never[]) => (stubbed.get('resolvePersonaConflict') ?? original as (...args: never[]) => unknown)(...args))
mockNuxtImport('useActionToast', original => (...args: never[]) => (stubbed.get('useActionToast') ?? original as (...args: never[]) => unknown)(...args))
mockNuxtImport('useRoute', original => (...args: never[]) => (stubbed.get('useRoute') ?? original as (...args: never[]) => unknown)(...args))
mockNuxtImport('useRouter', original => (...args: never[]) => (stubbed.get('useRouter') ?? original as (...args: never[]) => unknown)(...args))
// The retired read helpers, reached through the one ops client by their path.
const OPS_READS: Record<string, string> = { '/personas/conflicts': 'usePersonaConflicts' }
const idle = () => ({ data: ref(null), pending: ref(false), refreshing: ref(false), error: ref(null), refresh: () => {} })
mockNuxtImport('useOps', () => (path: string, query: never) => (stubbed.get(OPS_READS[path] ?? '') ?? idle)(query))
afterEach(() => {
  stubbed.clear()
})

// Nuxt UI and the ops composables are auto-imported in the app; here they are stand-ins and globals.
const stub = (tag: string, text?: (props: Record<string, unknown>) => string) => defineComponent({
  props: ['label', 'title', 'description'],
  setup(props, { slots, attrs }) {
    return () => h(tag, attrs, [text ? text(props) : '', slots.header?.(), slots.default?.(), slots.body?.()])
  },
})

const ui = {
  UBadge: stub('mark', p => String(p.label ?? '')),
  UButton: stub('button', p => String(p.label ?? '')),
  UCard: stub('section'),
  UInput: stub('span'),
  USelect: stub('span'),
  UPagination: stub('nav'),
  USlideover: stub('div'),
  USeparator: stub('hr'),
  UIcon: stub('i'),
  FetchErrorAlert: stub('aside', p => String(p.title ?? '')),
}


describe('KnownPlayersConflicts', () => {
  it('opens the conflict a deep link names, settles it, and drops the link on close', async () => {
    const query = ref<Record<string, unknown>>({ status: 'open', conflict: 'c1' })
    const replace = vi.fn(({ query: next }: { query: Record<string, unknown> }) => {
      query.value = next
    })
    const refresh = vi.fn()
    const toast = { success: vi.fn(), warning: vi.fn(), failure: vi.fn() }
    const getPersonaConflict = vi.fn().mockResolvedValue({ conflict: conflict(), claimant: persona({ id: 'p2' }), owner: persona() })
    const resolvePersonaConflict = vi.fn().mockResolvedValue({ id: 'c1', resolution: 'Kept', holderSlug: 'peng', mergedSlug: null, alsoResolved: 0 })
    stubImport('usePersonaConflicts', () => ({
      data: ref({ conflicts: [conflict()], total: 1, page: 1, pageSize: 25, open: 1, resolved: 0 }),
      pending: ref(false),
      error: ref(null),
      refresh,
    }))
    stubImport('getPersonaConflict', getPersonaConflict)
    stubImport('resolvePersonaConflict', resolvePersonaConflict)
    stubImport('useActionToast', () => toast)
    stubImport('useRoute', () => ({ get query() { return query.value } }))
    stubImport('useRouter', () => ({ replace }))
    stubImport('refDebounced', (source: unknown) => source)

    const wrapper = mount(KnownPlayersConflicts, {
      props: { status: 'Open' },
      global: { stubs: { ...ui, KnownPlayersConflictList, KnownPlayersConflictActions, KnownPlayersConflictCompare } },
    })
    await flushPromises()
    expect(getPersonaConflict).toHaveBeenCalledWith('c1')
    expect(wrapper.findAllComponents(KnownPlayersConflictCompare)).toHaveLength(1)
    expect(wrapper.findAll('[data-row]')).toHaveLength(1)

    wrapper.findComponent(KnownPlayersConflictActions).vm.$emit('resolve', { action: 'keep' })
    await flushPromises()
    expect(resolvePersonaConflict).toHaveBeenCalledWith('c1', { action: 'keep' })
    expect(toast.success).toHaveBeenCalledWith('Account kept by peng', undefined)
    expect(refresh).toHaveBeenCalled()
    expect(replace).toHaveBeenCalledWith({ query: { status: 'open', conflict: undefined } })
  })

  it('reports a failed resolution', async () => {
    const toast = { success: vi.fn(), warning: vi.fn(), failure: vi.fn() }
    stubImport('usePersonaConflicts', () => ({ data: ref(null), pending: ref(false), error: ref(null), refresh: vi.fn() }))
    stubImport('getPersonaConflict', vi.fn().mockResolvedValue({ conflict: conflict(), claimant: persona({ id: 'p2' }), owner: persona() }))
    stubImport('resolvePersonaConflict', vi.fn().mockRejectedValue({ data: { detail: 'This conflict is already resolved.' } }))
    stubImport('useActionToast', () => toast)
    stubImport('useRoute', () => ({ query: { conflict: 'c1' } }))
    stubImport('useRouter', () => ({ replace: vi.fn() }))
    stubImport('refDebounced', (source: unknown) => source)

    const wrapper = mount(KnownPlayersConflicts, {
      props: { status: 'Open' },
      global: { stubs: { ...ui, KnownPlayersConflictList, KnownPlayersConflictActions, KnownPlayersConflictCompare } },
    })
    await flushPromises()
    wrapper.findComponent(KnownPlayersConflictActions).vm.$emit('resolve', { action: 'keep' })
    await flushPromises()
    expect(toast.failure).toHaveBeenCalledWith('Conflict not resolved', 'This conflict is already resolved.')
    expect(wrapper.text()).toContain('No open conflict')
  })
})
