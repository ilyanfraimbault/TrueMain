import { afterEach, describe, expect, it, vi } from 'vitest'
import { writeToClipboard } from '~/utils/clipboard'

/**
 * The copy behind "Copy link" and `/download`'s "Send this page to my
 * computer". The legacy path matters: preprod is served over plain HTTP,
 * where `navigator.clipboard` does not exist.
 */
afterEach(() => {
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

function stubLegacyCopy(result: boolean | Error) {
  const execCommand = vi.fn(() => {
    if (result instanceof Error) throw result
    return result
  })
  Object.defineProperty(document, 'execCommand', { value: execCommand, configurable: true })
  return execCommand
}

describe('writeToClipboard', () => {
  it('uses the clipboard API where there is one', async () => {
    const writeText = vi.fn(async () => {})
    vi.stubGlobal('navigator', { clipboard: { writeText } })

    expect(await writeToClipboard('https://truemain.lol/download')).toBe(true)
    expect(writeText).toHaveBeenCalledWith('https://truemain.lol/download')
  })

  it('falls back to the legacy copy when the API refuses, and leaves no textarea behind', async () => {
    vi.stubGlobal('navigator', { clipboard: { writeText: vi.fn(async () => { throw new Error('denied') }) } })
    const execCommand = stubLegacyCopy(true)

    expect(await writeToClipboard('link')).toBe(true)
    expect(execCommand).toHaveBeenCalledWith('copy')
    expect(document.querySelector('textarea')).toBeNull()
  })

  it('copies through the legacy path where the API is missing (plain HTTP)', async () => {
    vi.stubGlobal('navigator', {})
    stubLegacyCopy(true)

    expect(await writeToClipboard('link')).toBe(true)
  })

  it('reports a refusal from either path', async () => {
    vi.stubGlobal('navigator', {})
    stubLegacyCopy(false)
    expect(await writeToClipboard('link')).toBe(false)

    stubLegacyCopy(new Error('blocked'))
    expect(await writeToClipboard('link')).toBe(false)
    expect(document.querySelector('textarea')).toBeNull()
  })
})
