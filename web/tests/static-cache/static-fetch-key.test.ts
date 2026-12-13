import { describe, expect, it } from 'vitest'
import { RUNE_TREE_KEY_PREFIX, staticFetchKey } from '#common/composables/useBuildAssets'

describe('staticFetchKey', () => {
  it('suffixes the prefix with the resolved patch', () => {
    expect(staticFetchKey('static-items', '16.15.1')).toBe('static-items-16.15.1')
  })

  it('falls back to `latest` while the patch is unresolved', () => {
    expect(staticFetchKey(RUNE_TREE_KEY_PREFIX, null)).toBe('rune-tree-latest')
    expect(staticFetchKey(RUNE_TREE_KEY_PREFIX, undefined)).toBe('rune-tree-latest')
    expect(staticFetchKey(RUNE_TREE_KEY_PREFIX, '')).toBe('rune-tree-latest')
  })

  it('honours a caller-supplied unresolved segment', () => {
    expect(staticFetchKey('static-items', null, 'deferred')).toBe('static-items-deferred')
  })

  it('is the key the prefetch plugin has to warm for the rune tree', () => {
    // The plugin and the composable must agree on the key: a bare `rune-tree`
    // written against a `rune-tree-latest` read leaves the warm-up dead and
    // every page refetching the tree. Both build the key here.
    expect(staticFetchKey(RUNE_TREE_KEY_PREFIX)).toBe('rune-tree-latest')
  })
})
