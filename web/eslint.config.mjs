import vueA11y from 'eslint-plugin-vuejs-accessibility'
import withNuxt from './.nuxt/eslint.config.mjs'

const ratchet = [
  '@typescript-eslint/no-dynamic-delete',
  '@typescript-eslint/no-unused-vars',
  'import/first',
  'import/no-duplicates',
  'no-useless-assignment',
  'vue/multi-word-component-names',
  'vue/return-in-computed-property',
]

const demoted = rule => rule.startsWith('vuejs-accessibility/') || ratchet.includes(rule)

// One alias for the site's `shared/` directory: `#shared/…` resolves the same from
// the app, the layers, the server and the tests, where `~~/shared/…` names the
// consuming app's root inside a layer.
const sharedAlias = {
  rules: {
    'no-restricted-imports': ['error', {
      patterns: [{ group: ['~~/shared/*', '~~/shared'], message: 'Import the site\'s shared/ directory through `#shared/…`.' }],
    }],
  },
}

export default withNuxt({ ignores: ['shared/contract/api.ts'] }, ...vueA11y.configs['flat/recommended'], sharedAlias).onResolved((configs) => {
  for (const { rules } of configs) {
    for (const [rule, entry] of Object.entries(rules ?? {})) {
      const [severity, ...options] = [entry].flat()
      if (demoted(rule) && (severity === 'error' || severity === 2))
        rules[rule] = ['warn', ...options]
    }
  }
})
