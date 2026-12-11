import { beforeEach } from 'vitest'

// Every page sits behind the operator session (`middleware/auth.global.ts`): the runtime
// suite runs signed in, as the operator does. Each test starts from an empty ops cache
// (#2306), so a payload one test fetched is never drawn, unrequested, in the next.
beforeEach(() => {
  useState('nuxt-session').value = { user: { username: 'operator' } }
  clearOpsCache()
  clearNuxtData()
})
