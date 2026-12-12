// Warms the static caches that no page has to resolve a patch for —
// `champion-static-list`, and the rune tree under its unresolved-patch key
// (`rune-tree-latest`, which is what `/api/static/rune-tree` with no `?patch=`
// answers) — while the user lands on any route. By the time they navigate to
// /champions the `useAsyncData` calls there hit `getCachedData` and skip the
// round trip.
//
// It calls the composables the pages call, so it warms exactly the keys they
// read: spelling a key out here is how this warm-up silently went dead once
// (#1231). An entry the server already rendered into the payload is not
// fetched again.
//
// Intentionally skips the patch-keyed items map — we'd have to guess which
// patch the user will look at and risk fetching the wrong one. For the same
// reason a page that *has* resolved a patch (`rune-tree-16.15`) still fetches:
// the warm entry only answers the unresolved-patch question.
export default defineNuxtPlugin(() => {
  useChampionStaticList()
  useStaticRuneTree(null)
})
