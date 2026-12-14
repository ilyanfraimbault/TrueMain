import { flushPromises } from '@vue/test-utils'
import { mountSuspended, registerEndpoint } from '@nuxt/test-utils/runtime'
import { createError } from 'h3'
import { describe, expect, it } from 'vitest'
import { defineComponent, h } from 'vue'
import { PageChampions, UApp } from '#components'

/**
 * A failed first load of `/champions` is one alert whose Retry re-runs the
 * failed fetch once per click (#2721).
 */

let directoryReads = 0
registerEndpoint('/api/champions/directory', () => {
  directoryReads++
  throw createError({ statusCode: 502 })
})
registerEndpoint('/api/static/champions', () => [])

describe('/champions list error', () => {
  it('offers Retry, which reads the directory again', async () => {
    const wrapper = await mountSuspended(defineComponent({
      setup: () => () => h(UApp, null, () => h(PageChampions)),
    }))
    await flushPromises()

    expect(wrapper.text()).toContain('Failed to load the champion list')
    const retry = wrapper.findAll('button').find(button => button.text() === 'Retry')
    expect(retry).toBeDefined()

    const before = directoryReads
    await retry!.trigger('click')
    await flushPromises()

    expect(directoryReads).toBeGreaterThan(before)
  })
})
