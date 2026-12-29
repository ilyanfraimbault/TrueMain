import { mount } from '@vue/test-utils'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { computed, ref, type Ref } from 'vue'
import BuildCore from '../app/components/build/BuildCore.vue'
import BuildTreeBlock from '../app/components/build/BuildTreeBlock.vue'
import ClientImportButton from '../app/components/ClientImportButton.vue'
import { useItemSetImport } from '~/composables/useItemSetImport'
import { useRuneImport } from '~/composables/useRuneImport'
import { flush, stubReactivity } from './nuxt-stubs'

/**
 * The build view's import buttons: the runes' in the core's
 * corner and the item set's in the tree's, each shown only with the client
 * there, each writing through the shell on its click and saying how it went.
 */

const ipc = vi.hoisted(() => ({ invoke: vi.fn() }))
vi.mock('@tauri-apps/api/core', () => ({ invoke: ipc.invoke }))

const connected = ref(true)
let toasts: { title: string, color?: string }[]

const global = {
  components: { ClientImportButton },
  stubs: {
    UTooltip: { template: '<div><slot /></div>' },
    UButton: { props: ['ariaLabel'], emits: ['click'], template: '<button :aria-label="ariaLabel" @click="$emit(\'click\')" />' },
    ChampionCoreSpells: true,
    ChampionCoreStarterItems: true,
    ChampionCoreSkillOrder: true,
    ChampionCoreBoots: true,
    ChampionCoreRunes: true,
    ChampionCoreBuildPath: true,
    ChampionBuildPanelBuildTree: true,
  },
}

beforeEach(() => {
  toasts = []
  connected.value = true
  ipc.invoke.mockReset()
  ipc.invoke.mockResolvedValue(null)
  stubReactivity()
  vi.stubGlobal('onScopeDispose', () => {})
  vi.stubGlobal('useLcuState', () => ({ state: computed(() => ({ connected: connected.value })) }))
  vi.stubGlobal('useStaticData', () => ({ items: ref({ 1055: {}, 3157: {}, 3089: {}, 3020: {} }) as Ref<Record<number, unknown>> }))
  vi.stubGlobal('useToast', () => ({ add: (toast: { title: string, color?: string }) => toasts.push(toast) }))
  vi.stubGlobal('useItemSetImport', useItemSetImport)
  vi.stubGlobal('useRuneImport', useRuneImport)
})

const build = (itemIds: number[]) => ({
  key: 'draft',
  core: { itemPath: { itemIds }, starterItems: { itemIds: [1055] }, boots: null },
  firstItemId: 3157,
  keystoneId: null,
  buildTree: [],
  games: 10,
  winRate: 0.5,
})

describe('the item set button', () => {
  const subject = (itemIds: number[]) => ({ championId: 103, champion: 'Ahri', build: build(itemIds) })

  it('writes the build on screen, its tree\'s other items the situational ones', async () => {
    const shown = { ...build([3157]), buildTree: [{ itemId: 3089, games: 6, wins: 3, pickRate: 0.6, children: [] }] }
    const wrapper = mount(BuildTreeBlock, { props: { build: shown, items: {}, itemSetSubject: { ...subject([3157]), build: shown } as never }, global })

    await wrapper.get('button[aria-label="Import items into the client"]').trigger('click')
    await flush()

    expect(ipc.invoke).toHaveBeenCalledWith('import_item_set', {
      championId: 103,
      champion: 'Ahri',
      build: { starter: [1055], boots: [], core: [3157], situational: [3089] },
    })
    expect(toasts).toEqual([expect.objectContaining({ title: 'Items imported', color: 'success' })])
  })

  it('refuses a build with nothing to write without asking the shell', async () => {
    const empty = { ...subject([]), build: { ...build([]), core: { itemPath: { itemIds: [] } } } }
    const wrapper = mount(BuildTreeBlock, { props: { build: build([]), items: {}, itemSetSubject: empty as never }, global })

    await wrapper.get('button').trigger('click')
    await flush()

    expect(ipc.invoke).not.toHaveBeenCalled()
    expect(toasts).toHaveLength(1)
  })

  it('is not offered without the client, or without a build to import', () => {
    connected.value = false
    expect(mount(BuildTreeBlock, { props: { build: build([3157]), items: {}, itemSetSubject: subject([3157]) as never }, global }).find('button').exists()).toBe(false)
    connected.value = true
    expect(mount(BuildTreeBlock, { props: { build: build([3157]), items: {}, itemSetSubject: null }, global }).find('button').exists()).toBe(false)
  })
})

describe('the rune button', () => {
  const props = {
    summonerSpells: null,
    starterItems: null,
    skillOrder: null,
    boots: null,
    runePage: { primaryStyleId: 8100, subStyleId: 8000, perkIds: [8112] },
    championStatic: null,
    itemsMap: {},
    summonersMap: {},
    runeTree: { styles: [], perks: {}, perkStyles: {}, shardSlots: [] },
    championName: 'Ahri',
  }

  it('pushes the page into the client and says so', async () => {
    const wrapper = mount(BuildCore, { props: props as never, global })

    await wrapper.get('button[aria-label="Import runes into the client"]').trigger('click')
    await flush()

    expect(ipc.invoke).toHaveBeenCalledWith('import_runes', { champion: 'Ahri', page: props.runePage })
    expect(toasts).toEqual([expect.objectContaining({ title: 'Runes imported', color: 'success' })])
  })

  it('tells the player to free a page when the client has none left', async () => {
    ipc.invoke.mockRejectedValue('no-slot')
    const wrapper = mount(BuildCore, { props: props as never, global })

    await wrapper.get('button').trigger('click')
    await flush()

    expect(toasts).toEqual([expect.objectContaining({ title: 'No free rune page', color: 'warning' })])
  })

  it('is not offered without a champion to name the page after', () => {
    expect(mount(BuildCore, { props: { ...props, championName: null } as never, global }).find('button').exists()).toBe(false)
  })
})
