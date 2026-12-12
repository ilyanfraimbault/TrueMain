import type { LogLevel } from '~/utils/log-level'

/**
 * The Logs tab of `/logs`: its filters, the server-paginated `GET /api/ops/logs`
 * fetch they drive, and the checkbox selection (#722). Split out of
 * `pages/logs.vue` (#1436).
 *
 * Filterable by minimum severity (`level`), category, named ops event
 * (`eventType`, exact match against the backend's static catalog), producing
 * process, exception presence, relative time window and a free-text search
 * (matched against message + exception). The endpoint paginates, so only one page
 * is ever held in memory.
 */
export function useLogsList() {
  const route = useRoute()
  const router = useRouter()

  // `level` is a MINIMUM threshold: Warning returns Warning + Error + Critical.
  // It defaults to Warning (#1415) so the first paint is failures, not a wall of
  // `Information`; an explicit `?level=` (including `?level=all`) still wins, and
  // "Clear" returns to Warning, the resting state, not to a filterless view.
  const list = usePagedList({
    defaults: {
      level: DEFAULT_LOG_LEVEL as 'all' | LogLevel,
      eventType: ALL as string,
      process: ALL as string,
      hasException: false,
      category: '',
      since: ALL as SinceWindow,
      search: '',
    },
    initial: { level: parseLevelQuery(route.query.level) },
    pageSize: 50,
    fetch: query => useOps('/logs', query),
  })
  const { data, filters, query } = list

  const levelItems = [
    { label: 'All levels', value: ALL },
    ...LOG_LEVELS.map(name => ({ label: name, value: name })),
  ]

  // Selecting a level rewrites `?level=` so the current view is always a shareable
  // link — and so a reload doesn't silently snap back to the default.
  watch(() => filters.level, (value) => {
    router.replace({
      query: {
        ...route.query,
        level: value === DEFAULT_LOG_LEVEL ? undefined : value,
      },
    })
  })

  function showAllLevels() {
    filters.level = ALL
  }

  const entries = computed(() => data.value?.entries ?? [])

  // Event and process filter options: the response carries the backend's static
  // catalogs on every page, so no extra request (or Mongo distinct) is needed.
  // Empty until the first response lands.
  const eventItems = computed(() => [
    { label: 'All events', value: ALL },
    ...(data.value?.eventTypes ?? []).map(name => ({ label: name, value: name })),
  ])
  const processItems = computed(() => [
    { label: 'All processes', value: ALL },
    ...(data.value?.processes ?? []).map(name => ({ label: name, value: name })),
  ])

  // Checkbox multi-select keyed by entry id (`get-row-id`), so the selection maps
  // straight back to entries. Cleared whenever the visible set changes (filter or
  // page) — a hidden selection would silently ride into the copied JSON.
  const rowSelection = ref<Record<string, boolean>>({})
  watch(query, () => {
    rowSelection.value = {}
  })

  const selectedEntries = computed(() =>
    entries.value.filter(entry => rowSelection.value[String(entry.id)]))
  // Full entries, pretty-printed — not the truncated table cells.
  const selectionJson = computed(() => JSON.stringify(selectedEntries.value, null, 2))

  return {
    ...list,
    levelItems,
    eventItems,
    processItems,
    showAllLevels,
    entries,
    rowSelection,
    selectedEntries,
    selectionJson,
  }
}
