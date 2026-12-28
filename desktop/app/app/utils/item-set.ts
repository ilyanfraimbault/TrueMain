import type { BuildTreeNodeReadModel } from '#shared/contract/api'
import type { Kit } from '~/types/kit'
import type { BuildCoreView } from '~/types/build'
import { kitPaths } from '~/utils/kit-tree'
import { drawnBranches } from '#common/utils/build-tree-layout'

/**
 * What the item set import sends the shell (`lcu::item_sets::BuildItems`):
 * the build's items by block, in the order the shop shows them. A block left
 * empty is not written — nothing here pads one.
 */
export interface ItemSetBuild {
  starter: number[]
  boots: number[]
  core: number[]
  situational: number[]
}

/**
 * The build's situational items: everything the tree on screen branches into
 * beyond the core path — the items it goes on to as well as the ones taken
 * instead — most played first, an item on several branches counted over all of
 * them. Read off the build itself, so the shop never offers an item the app
 * does not show. `tree` holds what followed the first item, which `path` starts with.
 */
export function situationalFromTree(tree: BuildTreeNodeReadModel[], path: number[]): number[] {
  const games = new Map<number, number>()
  const walk = (nodes: BuildTreeNodeReadModel[]) => {
    for (const node of drawnBranches(nodes)) {
      if (!path.includes(node.itemId)) games.set(node.itemId, (games.get(node.itemId) ?? 0) + node.games)
      walk(node.children)
    }
  }
  walk(tree)
  return [...games.entries()].sort((a, b) => b[1] - a[1]).map(([itemId]) => itemId)
}

/**
 * The set's blocks from the build on screen, every id checked against the
 * patch's items: one the game no longer has would sit in the shop as an empty
 * slot.
 */
export function itemSetBuild(core: BuildCoreView, situational: number[], known: (itemId: number) => boolean): ItemSetBuild {
  const keep = (ids: number[] | undefined) => (ids ?? []).filter(known)
  return {
    starter: keep(core.starterItems?.itemIds),
    boots: keep(core.boots?.itemIds),
    core: keep(core.itemPath?.itemIds),
    situational: keep(situational),
  }
}

/** Whether the set would have anything in it. */
export function hasItems(build: ItemSetBuild): boolean {
  return build.starter.length + build.boots.length + build.core.length + build.situational.length > 0
}

/** One titled block of a kit's set (`lcu::item_sets::NamedBlock`). */
export interface NamedItemBlock {
  title: string
  items: number[]
}

/**
 * A kit's set: the starter and the boots first, then one block per
 * path of its tree, the default path first and titled "Core" when it is the
 * only one; with branches each block is named by the item it ends on. Ids
 * the patch does not know are dropped, as for a build's set.
 */
export function kitItemSetBlocks(kit: Kit, name: (itemId: number) => string, known: (itemId: number) => boolean): NamedItemBlock[] {
  const keep = (ids: number[]) => ids.filter(known)
  const paths = kitPaths(kit.tree).map(keep).filter(path => path.length > 0)
  const titleOf = (path: number[], index: number) => {
    if (paths.length === 1) return 'Core'
    const label = index === 0 ? 'Core' : `Path ${index + 1}`
    return `${label} · ${name(path.at(-1)!)}`
  }
  return [
    { title: 'Starter', items: keep(kit.starter) },
    { title: 'Boots', items: keep(kit.boots) },
    ...paths.map((path, index) => ({ title: titleOf(path, index), items: path })),
  ].filter(block => block.items.length > 0)
}
