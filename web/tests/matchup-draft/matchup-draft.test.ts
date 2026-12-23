import { describe, expect, it } from 'vitest'
import { useMatchupDraft } from '#common/composables/useMatchupDraft'

/**
 * The matchup page's ten picks: the centre's role alone says which ally/enemy
 * pair is the matchup, and every other card is a context slot.
 */
describe('useMatchupDraft', () => {
  it('seeds the matchup from a deep link on its role\'s lane', () => {
    const draft = useMatchupDraft({ position: 'TOP', championId: 266, opponentChampionId: 777 })
    expect(draft.allySlots.value.TOP).toBe(266)
    expect(draft.enemySlots.value.TOP).toBe(777)
    expect(draft.playedChampionId.value).toBe(266)
    expect(draft.opponentChampionId.value).toBe(777)
    expect(draft.hasContextPicks.value).toBe(false)
  })

  it('ignores a deep-linked champion with no role to place it on', () => {
    const draft = useMatchupDraft({ position: null, championId: 266, opponentChampionId: 777 })
    expect(draft.playedChampionId.value).toBeNull()
    expect(draft.opponentChampionId.value).toBeNull()
    expect(Object.values(draft.allySlots.value).every(id => id === null)).toBe(true)
  })

  it('keeps the matchup\'s lane out of the context slots', () => {
    const draft = useMatchupDraft({ position: 'TOP', championId: 266, opponentChampionId: 777 })
    draft.setAlly('JUNGLE', 64)
    draft.setEnemy('MIDDLE', 103)
    expect(draft.contextAllySlots.value).toEqual({ TOP: null, JUNGLE: 64, MIDDLE: null, BOTTOM: null, UTILITY: null })
    expect(draft.contextEnemySlots.value).toEqual({ TOP: null, JUNGLE: null, MIDDLE: 103, BOTTOM: null, UTILITY: null })
    expect(draft.hasContextPicks.value).toBe(true)
  })

  it('re-reads the same picks when the role changes, clearing none', () => {
    const draft = useMatchupDraft({ position: 'TOP', championId: 266, opponentChampionId: 777 })
    draft.setAlly('JUNGLE', 64)
    draft.playedPosition.value = 'JUNGLE'
    expect(draft.playedChampionId.value).toBe(64)
    expect(draft.opponentChampionId.value).toBeNull()
    expect(draft.contextAllySlots.value.TOP).toBe(266)
    expect(draft.contextEnemySlots.value.TOP).toBe(777)

    draft.playedPosition.value = null
    expect(draft.playedChampionId.value).toBeNull()
    expect(draft.contextAllySlots.value.TOP).toBe(266)
    expect(draft.contextAllySlots.value.JUNGLE).toBe(64)
  })

  it('clears the context picks and keeps the matchup\'s two', () => {
    const draft = useMatchupDraft({ position: 'TOP', championId: 266, opponentChampionId: 777 })
    draft.setAlly('JUNGLE', 64)
    draft.setEnemy('MIDDLE', 103)
    draft.clearContext()
    expect(draft.allySlots.value).toEqual({ TOP: 266, JUNGLE: null, MIDDLE: null, BOTTOM: null, UTILITY: null })
    expect(draft.enemySlots.value).toEqual({ TOP: 777, JUNGLE: null, MIDDLE: null, BOTTOM: null, UTILITY: null })
    expect(draft.hasContextPicks.value).toBe(false)
  })

  it('clears every pick when no role is chosen', () => {
    const draft = useMatchupDraft({ position: null, championId: null, opponentChampionId: null })
    draft.setAlly('TOP', 266)
    draft.setEnemy('TOP', 777)
    expect(draft.hasContextPicks.value).toBe(true)
    draft.clearContext()
    expect(draft.hasContextPicks.value).toBe(false)
  })
})
