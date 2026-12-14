import type { NuxtApp } from '#app'

/**
 * `getCachedData` for a read whose answer does not move within a session (the DDragon
 * champion list, the champion slugs): a mount draws the payload Nuxt already holds for
 * the key without a request, while an explicit refresh still goes to the network.
 * Nuxt keeps that payload after unmount (`experimental.purgeCachedData: false`) until
 * the session ends (`plugins/session-data.client.ts`).
 */
export function sessionPayload<T>(key: string, nuxtApp: Pick<NuxtApp, 'payload'>, ctx: { cause: string }): T | undefined {
  return ctx.cause === 'initial' ? nuxtApp.payload.data[key] as T | undefined : undefined
}
