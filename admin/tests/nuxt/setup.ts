import { enableAutoUnmount } from '@vue/test-utils'
import { afterEach, beforeEach } from 'vitest'

// Every page sits behind the operator session (`middleware/auth.global.ts`): the runtime
// suite runs signed in, as the operator does. Each test starts from a fresh sign-in and
// with the previous test's components unmounted: signing out is what empties the ops
// cache (#2306, `plugins/ops-cache.client.ts`), so a payload one test fetched is never
// drawn, unrequested, in the next.
enableAutoUnmount(afterEach)

beforeEach(async () => {
  const session = useState<{ user: { username: string } } | null>('nuxt-session')
  session.value = null
  await nextTick()
  session.value = { user: { username: 'operator' } }
  // Every read, not only the payload's keys: a client-only app keeps them in `_asyncData`.
  clearNuxtData(Object.keys(useNuxtApp()._asyncData))
})
