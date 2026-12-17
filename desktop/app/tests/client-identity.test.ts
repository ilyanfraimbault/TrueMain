import { describe, expect, it } from 'vitest'
import { clientIdentity } from '~/utils/client-identity'

describe('clientIdentity', () => {
  it('splits the signed-in Riot ID into its two halves', () => {
    expect(clientIdentity('Me#EUW')).toEqual({ gameName: 'Me', tagLine: 'EUW' })
  })

  it('keeps a name without a tag line alone', () => {
    expect(clientIdentity('Me')).toEqual({ gameName: 'Me', tagLine: null })
  })

  it('reads a client that has not said who is signed in as logging in', () => {
    expect(clientIdentity(null)).toEqual({ gameName: 'Logging in…', tagLine: null })
    expect(clientIdentity(undefined)).toEqual({ gameName: 'Logging in…', tagLine: null })
  })
})
