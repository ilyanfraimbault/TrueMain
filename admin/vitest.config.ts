import { fileURLToPath } from 'node:url'
import vue from '@vitejs/plugin-vue'
import { defineVitestProject } from '@nuxt/test-utils/config'
import { defineConfig } from 'vitest/config'

// Two projects, as in `web/vitest.config.ts` (#1620). `unit` is the fast suite of pure
// functions and server code: a bare happy-dom environment, no Nuxt runtime. `nuxt` boots
// the real app for the tests under `tests/nuxt/` — components and composables that lean
// on auto-imports, `#components`, routing or `useFetch`, mocked with `mockNuxtImport` and
// `registerEndpoint` rather than stand-in globals.
export default defineConfig({
  test: {
    projects: [
      {
        // The single-file-component compiler, for the unit tests that still mount an
        // SFC with no auto-import in it (`ProcessSummaryView`).
        plugins: [vue()],
        test: {
          name: 'unit',
          environment: 'happy-dom',
          include: ['tests/**/*.test.ts'],
          exclude: ['tests/nuxt/**'],
        },
        resolve: {
          // The `web/layers/nitro` server utils this app extends import `h3` too: one copy, the
          // app's, as in the built server, so a test that mocks it mocks it for them as well.
          dedupe: ['h3'],
          alias: {
            '~~': fileURLToPath(new URL('./', import.meta.url)),
            // Mirror Nuxt 4's `~` → app/ alias so utils that import sibling modules
            // via `~/utils/...` resolve under Vitest the same way they do in the app.
            '~': fileURLToPath(new URL('./app', import.meta.url)),
            // The site's shared utils and types, aliased in `nuxt.config.ts` too.
            '#site-shared': fileURLToPath(new URL('../web/shared', import.meta.url)),
          },
        },
      },
      await defineVitestProject({
        test: {
          name: 'nuxt',
          environment: 'nuxt',
          testTimeout: 30_000,
          hookTimeout: 120_000,
          include: ['tests/nuxt/**/*.test.ts'],
          setupFiles: ['tests/nuxt/setup.ts'],
          environmentOptions: {
            nuxt: {
              domEnvironment: 'happy-dom',
            },
          },
        },
      }),
    ],
  },
})
