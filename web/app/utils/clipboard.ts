/**
 * Writes `text` to the clipboard; false when the browser refused.
 *
 * `navigator.clipboard` only exists in secure contexts. Production is HTTPS and
 * `localhost` counts as secure, but the preprod stack is reachable over plain
 * HTTP on an IP, where the modern API is simply undefined — hence the legacy
 * `execCommand` path, which is the difference between "copy works everywhere"
 * and "copy silently fails on the environment we test on".
 */
export async function writeToClipboard(text: string): Promise<boolean> {
  if (navigator.clipboard?.writeText) {
    try {
      await navigator.clipboard.writeText(text)
      return true
    }
    catch {
      // Fall through: a denied permission still has the legacy path left.
    }
  }

  const textarea = document.createElement('textarea')
  textarea.value = text
  // Keep it out of the layout and off screen readers, but still focusable —
  // `display: none` would make the selection (and therefore the copy) fail.
  textarea.setAttribute('readonly', '')
  textarea.setAttribute('aria-hidden', 'true')
  textarea.style.position = 'fixed'
  textarea.style.opacity = '0'
  try {
    document.body.appendChild(textarea)
    textarea.select()
    // Deprecated, and the only copy plain HTTP has.
    return document.execCommand('copy')
  }
  catch {
    return false
  }
  finally {
    textarea.remove()
  }
}
