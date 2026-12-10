/**
 * The hover cards that a tap opens (`TapTooltip`, the game-entity icons' `LazyTooltip`)
 * are Reka hover cards with `enable-touch` (#2726). Reka toggles one on a touch
 * `pointerup` of its trigger, but the `pointerdown` before it already counts as a
 * press outside the open card and dismisses it, so the `pointerup` reopened it: a
 * second tap on the icon could never close its card. A press on the card's own
 * trigger — the one open trigger — is therefore not "outside"; a press anywhere
 * else, another icon included, still closes it.
 */
export function keepOpenOnOwnTrigger(event: CustomEvent<{ originalEvent: PointerEvent }>): void {
  const target = event.detail.originalEvent.target
  if (target instanceof Element && target.closest('[data-grace-area-trigger][data-state="open"]')) {
    event.preventDefault()
  }
}
