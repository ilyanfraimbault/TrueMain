// Warms the champion list — `champion-static-list`, which no page has to resolve
// a patch for — while the user lands on any route. By the time they navigate to
// a page that reads it, the `useAsyncData` call there hits `getCachedData` and
// skips the round trip.
//
// It calls the composable the pages call, so it warms exactly the key they read:
// a key spelled out here would drift from theirs and silently warm nothing. An
// entry the server already rendered into the payload is not fetched again.
//
// Nothing patch-keyed is warmed (the rune tree, the item map): every page that
// reads one asks for the patch it resolved, so a guessed or unresolved-patch
// entry would be downloaded and never read.
export default defineNuxtPlugin(() => {
  useChampionStaticList()
})
