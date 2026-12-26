import { beforeEach, describe, expect, it } from 'vitest'
import { useLcuSimulator } from '~/composables/useLcuSimulator'
import { stubReactivity, stubUseState } from './nuxt-stubs'

/** The draft simulator answers the app's writes as the League client does. */

const AHRI = 103
const ZED = 238

beforeEach(() => {
  stubReactivity()
  stubUseState()
})

function simulator(turn: 'ban' | 'pick') {
  const sim = useLcuSimulator()
  sim.setTurn(turn)
  const mine = () => sim.session.value.actions.flat()
    .find(action => action.type === turn && action.actorCellId === sim.session.value.localPlayerCellId)!
  const send = (method: string, body: { championId?: number, completed?: boolean } | null, suffix = '') =>
    sim.answer({ id: 1, method, path: `/lol-champ-select/v1/session/actions/${mine().id}${suffix}`, body }, [AHRI, ZED], true)
  return { mine, send }
}

describe('the draft simulator\'s client', () => {
  for (const turn of ['pick', 'ban'] as const) {
    it(`hovers our ${turn}, then commits it with the champion named`, () => {
      const { mine, send } = simulator(turn)
      expect(send('PATCH', { championId: AHRI }).status).toBe(204)
      expect(mine()).toMatchObject({ championId: AHRI, completed: false })
      expect(send('PATCH', { championId: AHRI, completed: true }).status).toBe(204)
      expect(mine()).toMatchObject({ championId: AHRI, completed: true })
      expect(send('PATCH', { championId: ZED }).status).toBe(500)
    })

    it(`answers a bare completion of our ${turn} with a success and commits nothing`, () => {
      const { mine, send } = simulator(turn)
      send('PATCH', { championId: AHRI })
      expect(send('POST', null, '/complete').status).toBe(204)
      expect(mine()).toMatchObject({ championId: AHRI, completed: false })
    })
  }
})
