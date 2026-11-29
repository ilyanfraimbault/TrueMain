import { describe, expect, it } from 'vitest'
import type { KitNode } from '~/types/kit'
import {
  addChild,
  blockedItems,
  chainOf,
  cutAt,
  heldPath,
  itemsTo,
  kitOrder,
  kitPaths,
  maxDepth,
  nextKitStep,
  nodeAt,
  removeSubtree,
  swapNodes,
  replaceItem,
  treeDepth,
} from '~/utils/kit-tree'
import { dropTargetAt, layoutKitTree } from '~/utils/kit-tree-layout'

const n = (itemId: number, ...children: KitNode[]): KitNode => ({ itemId, children })

// Luden's → (Lich Bane → Rabadon's) | (Shadowflame → Zhonya's)
const LUDENS = 6655
const LICH = 3100
const RABADON = 3089
const SHADOWFLAME = 4645
const ZHONYA = 3157
const SORC = 3020
const tree = [n(LUDENS, n(LICH, n(RABADON)), n(SHADOWFLAME, n(ZHONYA)))]

describe('the tree', () => {
  it('trades two nodes, each with what follows it, siblings or not', () => {
    const swapped = swapNodes(tree, [0, 1], [0, 0], 6)!
    expect(kitPaths(swapped)).toEqual([[LUDENS, SHADOWFLAME, ZHONYA], [LUDENS, LICH, RABADON]])
    // Across the tree: Zhonya's under Lich Bane, Rabadon's under Shadowflame.
    expect(kitPaths(swapNodes(tree, [0, 0, 0], [0, 1, 0], 6)!)).toEqual([[LUDENS, LICH, ZHONYA], [LUDENS, SHADOWFLAME, RABADON]])
    // A branch moved up a row takes what follows it along.
    expect(kitPaths(swapNodes(tree, [0, 1], [0, 0, 0], 6)!)).toEqual([[LUDENS, LICH, SHADOWFLAME, ZHONYA], [LUDENS, RABADON]])
  })

  it('refuses a trade with itself, an ancestor, past the depth or with an item twice on a path', () => {
    expect(swapNodes(tree, [0, 1], [0, 1], 6)).toBeNull()
    expect(swapNodes(tree, [0], [0, 1, 0], 6)).toBeNull()
    expect(swapNodes(tree, [0, 1], [5], 6)).toBeNull()
    // Shadowflame → Zhonya's under Rabadon's: four items on a path, one past a depth of three.
    expect(swapNodes(tree, [0, 1], [0, 0, 0], 3)).toBeNull()
    const twice = [n(LUDENS, n(LICH, n(ZHONYA)), n(SHADOWFLAME, n(LICH)))]
    expect(swapNodes(twice, [0, 0, 0], [0, 1], 6)).toBeNull()
  })

  it('lists every path, the default first', () => {
    expect(kitPaths(tree)).toEqual([[LUDENS, LICH, RABADON], [LUDENS, SHADOWFLAME, ZHONYA]])
    expect(kitPaths([])).toEqual([])
  })

  it('measures its depth and leaves the boots their slot', () => {
    expect(treeDepth(tree)).toBe(3)
    expect(maxDepth([SORC])).toBe(5)
    expect(maxDepth([])).toBe(6)
  })

  it('finds a node and the items on the way to it', () => {
    expect(nodeAt(tree, [0, 1])?.itemId).toBe(SHADOWFLAME)
    expect(nodeAt(tree, [0, 5])).toBeNull()
    expect(itemsTo(tree, [0, 1, 0])).toEqual([LUDENS, SHADOWFLAME, ZHONYA])
    expect(itemsTo(tree, [0, 9])).toEqual([LUDENS])
  })

  it('blocks what would repeat an item on a path', () => {
    expect(blockedItems(tree, [0, 1], 'child')).toEqual([LUDENS, SHADOWFLAME])
    // Replacing Shadowflame: Luden's above it and Zhonya's under it.
    expect(blockedItems(tree, [0, 1], 'replace')).toEqual([LUDENS, ZHONYA])
  })

  it('replaces, adds and removes without touching the tree it was given', () => {
    const replaced = replaceItem(tree, [0, 0], 3135)
    expect(nodeAt(replaced, [0, 0])?.itemId).toBe(3135)
    expect(nodeAt(tree, [0, 0])?.itemId).toBe(LICH)
    expect(replaceItem(tree, [], 1)).toBe(tree)

    const added = addChild(tree, [0], 3135)
    expect(nodeAt(added, [0])?.children.map(child => child.itemId)).toEqual([LICH, SHADOWFLAME, 3135])
    expect(addChild([], [], LUDENS)).toEqual([n(LUDENS)])

    const removed = removeSubtree(tree, [0, 0])
    expect(kitPaths(removed)).toEqual([[LUDENS, SHADOWFLAME, ZHONYA]])
    expect(removeSubtree(tree, [])).toBe(tree)
  })

  it('makes a chain out of a path and cuts a tree to a depth', () => {
    expect(chainOf([1, 2, 3])).toEqual([n(1, n(2, n(3)))])
    expect(cutAt(tree, 2)).toEqual([n(LUDENS, n(LICH), n(SHADOWFLAME))])
    expect(cutAt(tree, 0)).toEqual([])
  })
})

describe('the walk from the held items', () => {
  it('starts on the first item, then follows the first child', () => {
    expect(nextKitStep(tree, [SORC], [], [])).toEqual({ itemId: LUDENS, isBoots: false })
    expect(nextKitStep(tree, [SORC], [LUDENS], [LUDENS])).toEqual({ itemId: LICH, isBoots: false })
  })

  it('follows the branch the held items took', () => {
    const held = [LUDENS, SORC, SHADOWFLAME]
    expect(heldPath(tree, held, held).map(node => node.itemId)).toEqual([LUDENS, SHADOWFLAME])
    expect(nextKitStep(tree, [SORC], held, held)).toEqual({ itemId: ZHONYA, isBoots: false })
  })

  it('takes the branch completed first when both were built', () => {
    expect(nextKitStep(tree, [SORC], [LUDENS, SHADOWFLAME, LICH], [LUDENS, LICH, SHADOWFLAME])).toEqual({ itemId: ZHONYA, isBoots: false })
    // An item held but never noted in the order counts after the noted ones.
    expect(heldPath(tree, [LUDENS, LICH], [LUDENS, SHADOWFLAME, LICH]).map(node => node.itemId)).toEqual([LUDENS, LICH])
  })

  it('asks for the boots once the branch is done, then has nothing left', () => {
    const done = [LUDENS, LICH, RABADON]
    expect(nextKitStep(tree, [SORC], done, done)).toEqual({ itemId: SORC, isBoots: true })
    expect(nextKitStep(tree, [SORC], done, [...done, SORC])).toBeNull()
    expect(nextKitStep(tree, [], done, done)).toBeNull()
  })

  it('takes any of its boots as done, and shows the ones held', () => {
    const MERCS = 3111
    const done = [LUDENS, LICH, RABADON]
    expect(nextKitStep(tree, [SORC, MERCS], done, [...done, MERCS])).toBeNull()
    expect(nextKitStep(tree, [SORC, MERCS], done, done)).toEqual({ itemId: SORC, isBoots: true })
    expect(kitOrder(tree, [SORC, MERCS], [LUDENS], [LUDENS, MERCS])[1]).toEqual({ itemId: MERCS, isBoots: true, state: 'Completed' })
  })

  it('takes upgraded boots as its boots done, and shows them', () => {
    const SPELLSLINGER = 3175
    const done = [LUDENS, LICH, RABADON]
    const finished = (id: number) => id === SORC || id === SPELLSLINGER
    expect(nextKitStep(tree, [SORC], done, [...done, SPELLSLINGER], finished)).toBeNull()
    expect(kitOrder(tree, [SORC], [LUDENS], [LUDENS, SPELLSLINGER], finished)[1]).toEqual({ itemId: SPELLSLINGER, isBoots: true, state: 'Completed' })
    // The plain Boots are no pair.
    expect(nextKitStep(tree, [SORC], done, [...done, 1001], finished)).toEqual({ itemId: SORC, isBoots: true })
  })

  it('lays the kit out as a row, the boots after the first item', () => {
    const held = [LUDENS, SHADOWFLAME]
    expect(kitOrder(tree, [SORC], held, held)).toEqual([
      { itemId: LUDENS, isBoots: false, state: 'Completed' },
      { itemId: SORC, isBoots: true, state: 'Upcoming' },
      { itemId: SHADOWFLAME, isBoots: false, state: 'Completed' },
      { itemId: ZHONYA, isBoots: false, state: 'Next' },
    ])
    expect(kitOrder(tree, [], [], [])).toEqual([
      { itemId: LUDENS, isBoots: false, state: 'Next' },
      { itemId: LICH, isBoots: false, state: 'Upcoming' },
      { itemId: RABADON, isBoots: false, state: 'Upcoming' },
    ])
    expect(kitOrder([], [SORC], [], [])).toEqual([{ itemId: SORC, isBoots: true, state: 'Next' }])
  })
})

describe('the layout', () => {
  it('centres a parent over its branches and marks the default path', () => {
    const layout = layoutKitTree(tree, { size: 10, hGap: 2, vGap: 4 })
    expect(layout.width).toBe(22)
    expect(layout.height).toBe(38)
    const at = (path: number[]) => layout.nodes.find(node => node.at.join() === path.join())!
    expect(at([0]).x).toBe(11)
    expect(at([0, 0]).x).toBe(5)
    expect(at([0, 1]).x).toBe(17)
    expect(layout.nodes.filter(node => node.main).map(node => node.itemId)).toEqual([LUDENS, LICH, RABADON])
    // The default path's edges are drawn last.
    expect(layout.edges.at(-1)!.child.main).toBe(true)
    expect(layoutKitTree([], { size: 10, hGap: 2, vGap: 4 })).toEqual({ nodes: [], edges: [], slots: [], width: 0, height: 0 })
  })

  it('finds the node a dragged one is nearest, among those it may trade with', () => {
    const layout = layoutKitTree(tree, { size: 10, hGap: 2, vGap: 4 })
    const any = () => true
    // Lich at x 5, Shadowflame at x 17, on the row at y 19; Rabadon's at 5 and Zhonya's at 17 on y 33.
    expect(dropTargetAt(layout, [0, 0], 18, 20, 10, any)).toEqual([0, 1])
    expect(dropTargetAt(layout, [0, 0], 5, 19, 10, any)).toBeNull()
    // Past the middle of the gap is the other's, before it still the node's own place.
    expect(dropTargetAt(layout, [0, 0], 12, 22, 10, any)).toEqual([0, 1])
    expect(dropTargetAt(layout, [0, 0], 10, 19, 10, any)).toBeNull()
    // Down a row, onto another branch.
    expect(dropTargetAt(layout, [0, 0], 17, 32, 10, any)).toEqual([0, 1, 0])
    // Only where `accepts` lets it go, and never far from every node.
    expect(dropTargetAt(layout, [0, 0], 17, 32, 10, to => to.length === 2)).toBeNull()
    expect(dropTargetAt(layout, [0, 0], 60, 60, 10, any)).toBeNull()
  })

  it('keys a node by its items, so it keeps its key through a swap', () => {
    const keys = (layout: ReturnType<typeof layoutKitTree>) => Object.fromEntries(layout.nodes.map(node => [node.key, node.at.join('.')]))
    const before = keys(layoutKitTree(tree, { size: 10, hGap: 2, vGap: 4 }))
    const after = keys(layoutKitTree(swapNodes(tree, [0, 1], [0, 0], 6)!, { size: 10, hGap: 2, vGap: 4 }))
    expect(before[`/${LUDENS}/${LICH}/${RABADON}`]).toBe('0.0.0')
    expect(after[`/${LUDENS}/${LICH}/${RABADON}`]).toBe('0.1.0')
    expect(after[`/${LUDENS}/${SHADOWFLAME}`]).toBe('0.0')
    // The same item twice among siblings still gets two keys.
    expect(layoutKitTree([n(LUDENS, n(LICH), n(LICH))], { size: 10, hGap: 2, vGap: 4 }).nodes.map(node => node.key))
      .toEqual([`/${LUDENS}`, `/${LUDENS}/${LICH}`, `/${LUDENS}/${LICH}~1`])
  })

  it('gives every row with room a slot beside its last node, never moving a node for it', () => {
    const layout = layoutKitTree(tree, { size: 10, hGap: 2, vGap: 4, slotDepth: 3 })
    expect(layout.width).toBe(46)
    expect(layout.height).toBe(38)
    const at = (path: number[]) => layout.nodes.find(node => node.at.join() === path.join())!
    // Luden's Echo over its two branches, each branch a straight line.
    expect([at([0]).x, at([0, 0]).x, at([0, 0, 0]).x, at([0, 1]).x, at([0, 1, 0]).x]).toEqual([17, 5, 5, 29, 29])
    expect(layout.slots.map(({ parentAt, after, branch, x, y }) => ({ parentAt, after, branch, x, y }))).toEqual([
      { parentAt: [0, 0], after: LICH, branch: true, x: 17, y: 33 },
      { parentAt: [0, 1], after: SHADOWFLAME, branch: true, x: 41, y: 33 },
      { parentAt: [0], after: LUDENS, branch: true, x: 41, y: 19 },
      { parentAt: [], after: null, branch: true, x: 29, y: 5 },
    ])
    // Under a leaf, the slot sits right below it; an empty tree is its first slot alone.
    const leaf = layoutKitTree([n(LUDENS)], { size: 10, hGap: 2, vGap: 4, slotDepth: 2 })
    expect(leaf.slots[0]).toMatchObject({ parentAt: [0], branch: false, x: 5, y: 19 })
    expect(layoutKitTree([], { size: 10, hGap: 2, vGap: 4, slotDepth: 6 })).toMatchObject({ slots: [{ parentAt: [], branch: false, x: 5, y: 5 }], width: 10, height: 10 })
  })

  it('keeps a single path one straight line, each slot beside its item', () => {
    const chain = [n(LUDENS, n(LICH, n(RABADON)))]
    const layout = layoutKitTree(chain, { size: 10, hGap: 2, vGap: 4, slotDepth: 6 })
    expect(new Set(layout.nodes.map(node => node.x))).toEqual(new Set([5]))
    expect(layout.slots.map(({ x, y, branch }) => [x, y, branch])).toEqual([[5, 47, false], [17, 33, true], [17, 19, true], [17, 5, true]])
  })
})
