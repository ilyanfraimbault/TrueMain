/** How long a card armed by an ally's pick intent waits for its second click. */
export const ARMED_MS = 4000

/**
 * A click on a suggested champion, the same in both phases: on our open pick
 * or ban — the one the list ranks for — it selects the champion, hovering it in
 * the client as a click on it in the client would; the commit button
 * (`DraftCommitButton`) then locks or bans it. A champion an ally is showing as
 * their pick intent asks first, by arming the card until a second click.
 * Anywhere else (out of turn, a ban list shown while the planning phase writes
 * our pick intent, a champion the client would refuse or already shows
 * selected, a tape) the click previews the champion's build, as it always did.
 */
export function useDraftCardClick(mode: () => 'pick' | 'ban', preview: (championId: number) => void) {
  const { writable, kind, pending, availability, allyHovering, allyName, hover } = useChampSelectActions()

  const armed = ref<number | null>(null)
  let disarm: ReturnType<typeof setTimeout> | undefined

  function setArmed(championId: number | null) {
    clearTimeout(disarm)
    armed.value = championId
    if (championId !== null) disarm = setTimeout(() => { armed.value = null }, ARMED_MS)
  }

  onBeforeUnmount(() => clearTimeout(disarm))
  // The draft moved: an armed question no longer stands.
  watch(() => [kind.value, mode()].join(':'), () => setArmed(null))

  /** A click writes the list's own kind: a ban list never declares a pick intent. */
  const ours = () => writable.value && kind.value === mode()

  /** Whether a click on `championId` selects it, rather than previewing its build. */
  function selects(championId: number) {
    return ours() && availability(championId).allowed
  }

  /**
   * What the card says over its art: why it cannot be selected, or the armed
   * question. The client's selection is said by the card itself — ringed.
   */
  function status(championId: number): { text: string, tone: 'primary' | 'warning' | 'muted' } | null {
    if (!ours()) return null
    if (armed.value === championId) {
      const ally = allyHovering(championId)
      return { text: ally ? `${allyName(ally)}'s pick — click again` : 'Click again', tone: 'warning' }
    }
    const { allowed, reason } = availability(championId)
    if (allowed || !reason || reason === 'Hovered in the client') return null
    return { text: reason, tone: 'muted' }
  }

  function click(championId: number) {
    if (!selects(championId)) {
      setArmed(null)
      preview(championId)
      return
    }
    if (pending.value) return
    if (kind.value === 'pick' && allyHovering(championId) && armed.value !== championId) {
      setArmed(championId)
      return
    }
    setArmed(null)
    void hover(championId)
  }

  return { selects, status, click, armed }
}
