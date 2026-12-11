/**
 * The Audit page's filters and the paged `GET /api/ops/audit-events` they drive
 * (#2288). `?targetType=&targetId=` narrows it to one entity — a link from
 * elsewhere lands on that entity's trail — and stays until cleared.
 */
export function useAuditList() {
  const route = useRoute()
  const router = useRouter()
  const queryText = (raw: unknown) => (typeof raw === 'string' && raw.trim() ? raw.trim() : undefined)

  const list = usePagedList({
    defaults: {
      action: ALL as string,
      actor: ALL as string,
      targetType: ALL as string,
      targetId: undefined as string | undefined,
      since: ALL as SinceWindow,
      search: '',
    },
    initial: { targetType: queryText(route.query.targetType) ?? ALL, targetId: queryText(route.query.targetId) },
    pageSize: 50,
    fetch: query => useOps('/audit-events', query),
  })
  const { data, filters } = list

  const all = (label: string) => ({ label, value: ALL })
  const actionItems = computed(() => [
    all('All actions'),
    ...(data.value?.actions ?? []).map(a => ({ label: a.label, value: a.name })),
  ])
  const actorItems = computed(() => [all('Anyone'), ...(data.value?.actors ?? []).map(a => ({ label: a, value: a }))])
  const targetTypeItems = computed(() => [
    all('Any target'),
    ...(data.value?.targetTypes ?? []).map(t => ({ label: t, value: t })),
  ])

  function clearTarget() {
    filters.targetId = undefined
    const { targetId: _id, targetType: _type, ...rest } = route.query
    router.replace({ query: rest })
  }

  function resetFilters() {
    list.resetFilters()
    clearTarget()
  }

  return {
    ...list,
    actionItems,
    actorItems,
    targetTypeItems,
    clearTarget,
    resetFilters,
    entries: computed(() => data.value?.entries ?? []),
  }
}
