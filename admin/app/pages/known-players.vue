<script setup lang="ts">
// Known players — the operator's view of the people the scrapers group Riot accounts
// under. Three questions: who is listed, with what (the players tab: list, manual
// add and edit, unlink, removal); which accounts do two known players claim (the
// conflict queue); and which known players share a name with no account in
// common (the homonyms queue). `?status=open|resolved|homonyms` deep-links them.
import type { PersonaConflictStatus } from '#site-shared/contract/api'

type Tab = 'players' | 'open' | 'resolved' | 'homonyms'

const tab = useQueryTab<Tab>('status', ['players', 'open', 'resolved', 'homonyms'], 'players', {
  // Each tab keeps its own deep link: `?player=` for the players, `?conflict=` for the queue.
  otherQuery: (value, { conflict, player, ...rest }) =>
    value === 'players' ? { ...rest, player } : { ...rest, conflict },
})
const status = computed<PersonaConflictStatus>({
  get: () => (tab.value === 'resolved' ? 'Resolved' : 'Open'),
  set: (value) => { tab.value = value === 'Resolved' ? 'resolved' : 'open' },
})

interface ConflictsPanel { refresh: () => void, pending: boolean, counts: { open: number | null, resolved: number | null } }
interface DirectoryPanel { refresh: () => void, pending: boolean }
interface HomonymsPanel { refresh: () => void, pending: boolean, total: number | null }
const conflicts = ref<ConflictsPanel | null>(null)
const directory = ref<DirectoryPanel | null>(null)
const homonyms = ref<HomonymsPanel | null>(null)

const TABS: { value: Tab, label: string, icon: string }[] = [
  { value: 'players', label: 'Players', icon: 'i-lucide-users' },
  { value: 'open', label: 'Open conflicts', icon: 'i-lucide-git-pull-request-arrow' },
  { value: 'resolved', label: 'Resolved conflicts', icon: 'i-lucide-check-check' },
  { value: 'homonyms', label: 'Homonyms', icon: 'i-lucide-copy' },
]

// A `UTabs`: a tablist with `aria-selected` and arrow keys.
const tabItems = computed(() => TABS.map(item => ({ ...item, label: label(item.value, item.label) })))

function label(value: Tab, text: string) {
  const count = tabCount(value)
  return count === null ? text : `${text} · ${count}`
}

/** A tab's count, `null` while its queue's page is on the way or for a tab not open yet. */
function tabCount(value: Tab): number | null {
  if (value === 'homonyms') {
    return homonyms.value?.total ?? null
  }
  const counts = conflicts.value?.counts
  if (value === 'players' || !counts) {
    return null
  }
  return value === 'open' ? counts.open : counts.resolved
}

const panel = computed(() => {
  if (tab.value === 'players') {
    return directory.value
  }
  return tab.value === 'homonyms' ? homonyms.value : conflicts.value
})
const pending = computed(() => panel.value?.pending ?? false)

function refresh() {
  panel.value?.refresh()
}
</script>

<template>
  <AdminPage id="known-players" title="Known players" icon="i-lucide-badge-check" :refreshing="pending" @refresh="refresh()">
    <template #toolbar>
      <UDashboardToolbar>
        <template #left>
          <UTabs
            :model-value="tab"
            :items="tabItems"
            :content="false"
            variant="pill"
            size="sm"
            @update:model-value="value => tab = value as Tab"
          />
        </template>
      </UDashboardToolbar>
    </template>

    <template #body>
      <KnownPlayersDirectory v-if="tab === 'players'" ref="directory" />
      <KnownPlayersHomonyms v-else-if="tab === 'homonyms'" ref="homonyms" />
      <KnownPlayersConflicts v-else ref="conflicts" v-model:status="status" />
    </template>
  </AdminPage>
</template>
