/**
 * Empty Nuxt's data cache the moment the session ends, so nothing fetched under the
 * session that ended is drawn under the next one.
 *
 * Both ways out clear the client session — the user menu's logout and the session-expiry
 * interceptor's 401 sign-out (`session-expiry.client.ts`) — so watching `loggedIn` covers
 * them without touching either.
 *
 * Every key Nuxt holds, not only those with a payload: clearing a read whose first
 * request is still in flight drops its answer when it lands. The payloads go first
 * because an ops read's `default` reads the payload of its panel's current key
 * (`useOps`), and `clearNuxtData` resets each entry to that default one key at a time.
 */
export default defineNuxtPlugin((nuxtApp) => {
  const { loggedIn } = useUserSession()
  watch(loggedIn, (isLoggedIn) => {
    if (isLoggedIn) {
      return
    }
    const keys = [...new Set([...Object.keys(nuxtApp._asyncData), ...Object.keys(nuxtApp.payload.data)])]
    for (const key of keys) {
      Reflect.deleteProperty(nuxtApp.payload.data, key)
    }
    clearNuxtData(keys)
  })
})
