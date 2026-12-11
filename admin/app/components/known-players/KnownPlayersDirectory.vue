<script setup lang="ts">
// The known players (#2019): every person the scrapers — or an operator — group
// Riot accounts under, with what still needs a decision (an account in conflict,
// one TrueMain does not track yet). A row opens the edit panel; "Add" creates one
// by hand. `?player=<id>` deep-links the panel.
import type { PersonaListView } from '~~/shared/types/ops/known-players'
import type { PersonaEditedResponse, PersonaListRowReadModel } from '#site-shared/contract/api'
import { formatNumber } from '~~/shared/utils/format'
import { accountOutcomeMessage, PERSONA_SOURCES, VIEW_ITEMS } from '~~/shared/utils/known-players'

const route = useRoute()
const router = useRouter()

const sourceItems = [{ label: 'All sources', value: ALL }, ...PERSONA_SOURCES.map(s => ({ label: s, value: s }))]
const { filters, page, pageSize, hasActiveFilters, resetFilters, data, pending, error, refresh, total } = usePagedList({
  defaults: { view: 'All' as PersonaListView, source: ALL as string, search: '' },
  pageSize: 25,
  // `All` is the endpoint's default view, left out like any "all" filter.
  toQuery: ({ view, ...rest }) => ({ ...rest, view: view === 'All' ? undefined : view }),
  fetch: query => useOps('/personas', query),
})
const personas = computed(() => data.value?.personas ?? [])
const emptyText = computed(() => hasActiveFilters.value ? 'No known player matches these filters.' : 'No known player yet.')

// The edit panel, mirrored in `?player=` so it survives a reload and can be shared.
const openId = ref<string | null>(typeof route.query.player === 'string' ? route.query.player : null)
const detailOpen = computed({
  get: () => openId.value !== null,
  set: (open) => {
    if (!open) {
      openId.value = null
    }
  },
})
// A ⌘K jump to another player while this tab is open only moves the query (#2290).
useQueryValue('player', (id) => {
  openId.value = id
})
watch(openId, (id) => {
  router.replace({ query: { ...route.query, player: id ?? undefined } })
})

function open(persona: Pick<PersonaListRowReadModel, 'id'>) {
  openId.value = persona.id
}

const createOpen = ref(false)
const toast = useActionToast()

function created(edited: PersonaEditedResponse) {
  createOpen.value = false
  const outcome = edited.accounts[0] ? accountOutcomeMessage(edited.accounts[0].status) : null
  toast.success(`${edited.slug} added`, outcome ? `${outcome.title}. ${outcome.description ?? ''}`.trim() : undefined)
  refresh()
  open(edited)
}

defineExpose({ refresh, pending })
</script>

<template>
  <section>
    <div class="flex flex-wrap items-center gap-2 mb-3">
      <UInput v-model="filters.search" aria-label="Search known players" icon="i-lucide-search" placeholder="Name, slug or Riot ID" class="w-full sm:w-64" :loading="pending" />
      <USelect v-model="filters.view" :items="VIEW_ITEMS" icon="i-lucide-list-filter" class="w-52" aria-label="Which known players" />
      <USelect v-model="filters.source" :items="sourceItems" icon="i-lucide-database" class="w-48" aria-label="Source" />
      <UButton v-if="hasActiveFilters" icon="i-lucide-x" color="neutral" variant="ghost" label="Clear" @click="resetFilters" />
      <UButton data-add class="ml-auto" icon="i-lucide-user-plus" label="Add known player" @click="createOpen = true" />
    </div>

    <FetchErrorAlert v-if="error" :error="error" title="Failed to load the known players" class="mb-4" />

    <UCard :ui="{ body: 'p-0 sm:p-0' }">
      <template #header>
        <div class="flex items-center justify-between gap-2">
          <p class="text-sm font-medium text-highlighted">
            Known players
          </p>
          <UBadge v-if="!pending" color="neutral" variant="subtle" :label="`${formatNumber(total)} ${total === 1 ? 'player' : 'players'}`" />
        </div>
      </template>

      <KnownPlayersList :personas="personas" :pending="pending" :empty-text="emptyText" @open="open" />

      <ServerPagination v-model:page="page" :total="total" :page-size="pageSize" :pending="pending" class="border-t border-default px-4 py-3" />
    </UCard>

    <USlideover v-model:open="detailOpen" title="Known player" :ui="{ content: 'sm:max-w-2xl' }">
      <template #body>
        <KnownPlayersEditor v-if="openId" :persona-id="openId" @changed="refresh()" />
      </template>
    </USlideover>

    <UModal v-model:open="createOpen" title="Add a known player" description="Everything added here carries the source manual.">
      <template #body>
        <KnownPlayersCreate @created="created" @cancel="createOpen = false" />
      </template>
    </UModal>
  </section>
</template>
