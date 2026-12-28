import { describe, expect, it } from 'vitest'
import type { BuildCoreView, BuildTreeNodeReadModel } from '~/types/build'
import { layoutBuildTree } from '#common/utils/build-tree-layout'
import { hasItems, itemSetBuild, situationalFromTree } from '~/utils/item-set'

function node(itemId: number, games: number, children: BuildTreeNodeReadModel[] = []): BuildTreeNodeReadModel {
  return { itemId, games, wins: 0, pickRate: 0, children }
}

const measured = { games: 10, pickRate: 0.5, winRate: 0.5 }

describe('situationalFromTree', () => {
  it('collects every item of the tree beyond the path, most played first', () => {
    // The tree is what followed the first item (6655), which the path starts with.
    const tree = [
      node(4645, 50, [node(3089, 30, [node(3135, 25)]), node(3157, 12), node(3135, 8)]),
      node(3157, 20, [node(3102, 4)]),
      node(3165, 5),
    ]
    expect(situationalFromTree(tree, [6655, 4645, 3089])).toEqual([3135, 3157, 3165, 3102])
  })

  it('leaves out the branches the tree does not draw', () => {
    const tree = [node(4645, 50), node(3157, 20), node(3165, 9), node(3102, 8), node(3135, 7), node(3003, 6)]
    const drawn = layoutBuildTree(tree, 6655, [6655, 4645], { itemSize: 28, hGap: 10, vGap: 20 }).flat.map(entry => entry.itemId)
    const situational = situationalFromTree(tree, [6655, 4645])
    expect(situational).toEqual([3157, 3165, 3102])
    expect(new Set([6655, 4645, ...situational])).toEqual(new Set(drawn))
  })

  it('has nothing to add to a tree that is the path', () => {
    expect(situationalFromTree([node(4645, 5)], [6655, 4645])).toEqual([])
    expect(situationalFromTree([], [6655])).toEqual([])
  })
})

describe('itemSetBuild', () => {
  const core: BuildCoreView = {
    starterItems: { ...measured, itemIds: [1056, 2003, 2003] },
    boots: { ...measured, itemIds: [3020] },
    itemPath: { ...measured, itemIds: [6655, 999999, 4645] },
    summonerSpells: null,
    skillOrder: null,
    runePage: null,
  }

  it('keeps every block in order and drops ids the patch does not have', () => {
    const build = itemSetBuild(core, [3135, 888888], itemId => itemId < 100000)
    expect(build).toEqual({ starter: [1056, 2003, 2003], boots: [3020], core: [6655, 4645], situational: [3135] })
    expect(hasItems(build)).toBe(true)
  })

  it('is empty when the build has nothing known', () => {
    expect(hasItems(itemSetBuild({ ...core, starterItems: null, boots: null, itemPath: null }, [], () => true))).toBe(false)
  })
})
