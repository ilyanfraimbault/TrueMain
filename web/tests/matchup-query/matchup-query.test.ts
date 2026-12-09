import { describe, expect, it } from 'vitest'
import { matchupQueryWithIds } from '~/utils/matchup-query'

/**
 * `/matchup` reads champion ids from its URL; a shared link may name the
 * champions instead (#2723).
 */

const SLUGS = { 103: 'ahri', 238: 'zed' }

describe('matchupQueryWithIds', () => {
  it('rewrites known slugs to ids and keeps the other parameters', () => {
    expect(matchupQueryWithIds({ champion: 'ahri', opponent: 'Zed', position: 'MIDDLE', utm_source: 'x' }, SLUGS))
      .toEqual({ champion: '103', opponent: '238', position: 'MIDDLE', utm_source: 'x' })
  })

  it('drops an unknown slug so the URL claims no pick the board lacks', () => {
    expect(matchupQueryWithIds({ champion: 'ahri', opponent: 'notachamp' }, SLUGS))
      .toEqual({ champion: '103', opponent: undefined })
  })

  it('changes nothing when the query already holds ids', () => {
    expect(matchupQueryWithIds({ champion: '103', opponent: '238' }, SLUGS)).toBeNull()
    expect(matchupQueryWithIds({}, SLUGS)).toBeNull()
  })

  it('keeps every slug when the slug map did not load', () => {
    expect(matchupQueryWithIds({ champion: 'ahri', opponent: 'zed' }, {})).toBeNull()
    expect(matchupQueryWithIds({ champion: 'ahri' }, null)).toBeNull()
  })
})
