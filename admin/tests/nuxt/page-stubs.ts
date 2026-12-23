import { defineComponent, h } from 'vue'

/**
 * What the tests that mount a whole page share.
 *
 * Stand-ins for what a page mounts but happy-dom cannot run:
 * - `chartStubs` replaces the `vue-chrts` charts `nuxt-charts` registers (`NcBarChart`,
 *   `NcAreaChart`): their unovis tooltip's `MutationObserver` throws on unmount there.
 *   A page test mocks the module with them —
 *   `vi.mock('../../node_modules/nuxt-charts/dist/runtime/vue-chrts.js', async () => (await import('./page-stubs')).chartStubs)` —
 *   and each draws a `[data-plot]` box carrying its row count.
 * - `pageStubs` replaces `UTooltip`, which needs the `UApp` provider a page is mounted without.
 *
 * And `emitModel` / `emitFrom`, which move a page's controls as the operator does.
 */
const plot = (name: string) => defineComponent({
  name,
  inheritAttrs: false,
  props: { data: { type: Array, default: () => [] } },
  setup: props => () => h('div', { 'data-plot': name, 'data-rows': props.data.length }),
})

export const chartStubs = {
  BarChart: plot('BarChart'),
  AreaChart: plot('AreaChart'),
}

export const pageStubs = {
  UTooltip: { template: '<span><slot /></span>' },
}

interface Node {
  component?: Instance | null
  children?: unknown
  suspense?: { activeBranch: Node | null } | null
}
interface Instance {
  type: { __name?: string, name?: string }
  vnode: { props: Record<string, unknown> | null }
  subTree: Node
}

function findInstances(root: Node | null | undefined, name: string, found: Instance[] = []): Instance[] {
  if (!root) {
    return found
  }
  if (root.component) {
    const type = root.component.type
    if ((type.__name ?? type.name) === name) {
      found.push(root.component)
    }
    findInstances(root.component.subTree, name, found)
  }
  if (Array.isArray(root.children)) {
    for (const child of root.children) {
      findInstances(child as Node, name, found)
    }
  }
  findInstances(root.suspense?.activeBranch, name, found)
  return found
}

type Mounted = { vm: { $: { subTree: unknown } } }

/**
 * Fires `listener` (a vnode prop: `onUpdate:modelValue`, `onShowAllLevels`, ...) the page
 * bound on the `name` component whose `aria-label` is `label`; with a number, on the n-th
 * one (the first one when nothing is given).
 */
export async function emitFrom(wrapper: Mounted, name: string, listener: string, value: unknown, label: string | number = 0) {
  const instances = findInstances(wrapper.vm.$.subTree as Node, name)
  const control = typeof label === 'number'
    ? instances[label]
    : instances.find(instance => instance.vnode.props?.['aria-label'] === label)
  const handler = control?.vnode.props?.[listener] as ((value: unknown) => void) | undefined
  if (!handler) {
    throw new Error(`No ${name} ${typeof label === 'number' ? `#${label}` : `labelled "${label}"`} listening to ${listener} on the page`)
  }
  handler(value)
  await nextTick()
}

/** Moves a Nuxt UI control the way the operator does: its `update:<model>` (see `emitFrom`). */
export function emitModel(wrapper: Mounted, name: string, value: unknown, label: string | number = 0, model = 'modelValue') {
  return emitFrom(wrapper, name, `onUpdate:${model}`, value, label)
}
