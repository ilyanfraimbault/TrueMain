/**
 * Empty Nuxt's data cache the moment the session ends, so nothing fetched under the
 * session that ended is drawn under the next one.
 *
 * Both ways out clear the client session — the user menu's logout and the session-expiry
 * interceptor's 401 sign-out (`session-expiry.client.ts`) — so watching `loggedIn` covers
 * them without touching either.
 *
 * Every key Nuxt holds, with or without a payload: clearing a read whose first request
 * is still in flight drops its answer when it lands, and a payload no entry holds any
 * more is still what an ops read draws when its panel comes back (`useOps`).
 */
export default defineNuxtPlugin((nuxtApp) => {
  const { loggedIn } = useUserSession()
  watch(loggedIn, (isLoggedIn) => {
    if (isLoggedIn) {
      return
    }
    clearNuxtData([...new Set([...Object.keys(nuxtApp._asyncData), ...Object.keys(nuxtApp.payload.data)])])
  })
})
