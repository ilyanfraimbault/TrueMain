import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { mountSuspended, registerEndpoint } from '@nuxt/test-utils/runtime'
import satori from 'satori'
import { describe, expect, it } from 'vitest'
import type { Component } from 'vue'
import ChampionCard from '~/components/OgImage/Champion.satori.vue'
import TruemainCard from '~/components/OgImage/Truemain.satori.vue'
import type { ChampionOgCard, TruemainOgCard } from '#shared/types/og-card'

/**
 * Satori clips whatever falls past the canvas without a warning, so a card whose
 * column outgrows 630 px still renders, just without its footer. These tests lay
 * each card out with the real Satori and assert that every node it places, the
 * footer's `truemain.lol` included, ends inside the 1200×630 canvas.
 *
 * The mounted DOM is handed to Satori the way nuxt-og-image hands it the island:
 * inside a fixed-size flex wrapper, the card's root stretched to 100% × 100%.
 * Portraits are left out of the fixtures so the layout never waits on a fetch.
 */

const WIDTH = 1200
const HEIGHT = 630

const fonts = ([400, 600, 700] as const).map(weight => ({
  name: 'Inter',
  weight,
  style: 'normal' as const,
  data: readFileSync(join(process.cwd(), `public/fonts/og/inter-latin-${weight}-normal.woff`)),
}))

interface SatoriNode {
  type: string
  props: Record<string, unknown> & { style?: Record<string, string>, children?: (SatoriNode | string)[] | string }
}

/** Splits an inline style on the semicolons outside `rgba(...)` and friends. */
function parseStyle(css: string): Record<string, string> {
  const style: Record<string, string> = {}
  let depth = 0
  let start = 0
  const declarations: string[] = []
  for (let i = 0; i < css.length; i++) {
    if (css[i] === '(') depth++
    else if (css[i] === ')') depth--
    else if (css[i] === ';' && depth === 0) {
      declarations.push(css.slice(start, i))
      start = i + 1
    }
  }
  declarations.push(css.slice(start))
  for (const declaration of declarations) {
    const colon = declaration.indexOf(':')
    if (colon < 0) continue
    const name = declaration.slice(0, colon).trim().replace(/-([a-z])/g, (_, c: string) => c.toUpperCase())
    style[name] = declaration.slice(colon + 1).trim()
  }
  return style
}

/** The SVG mark only occupies its box here, so it becomes a plain box of that size. */
function toSatori(element: Element): SatoriNode {
  if (element.tagName.toLowerCase() === 'svg') {
    return {
      type: 'div',
      props: { style: { display: 'flex', width: `${element.getAttribute('width')}px`, height: `${element.getAttribute('height')}px` } },
    }
  }
  const children: (SatoriNode | string)[] = []
  for (const child of Array.from(element.childNodes)) {
    if (child.nodeType === 1) children.push(toSatori(child as Element))
    else if (child.nodeType === 3 && child.textContent?.trim()) children.push(child.textContent.trim())
  }
  return {
    type: element.tagName.toLowerCase(),
    props: {
      style: parseStyle(element.getAttribute('style') ?? ''),
      // A lone string child is what makes Satori report the node's `textContent`.
      children: children.length === 1 && typeof children[0] === 'string' ? children[0] : children,
    },
  }
}

interface Placed { type: string, top: number, left: number, width: number, height: number, textContent?: string }

async function layOut(card: Component, props: Record<string, unknown>): Promise<Placed[]> {
  const wrapper = await mountSuspended(card, { props })
  const root = toSatori(wrapper.element as Element)
  root.props.style = { width: '100%', height: '100%', ...root.props.style }
  const canvas: SatoriNode = {
    type: 'div',
    props: { style: { position: 'relative', display: 'flex', width: `${WIDTH}px`, height: `${HEIGHT}px`, overflow: 'hidden' }, children: [root] },
  }
  const placed: Placed[] = []
  await satori(canvas as Parameters<typeof satori>[0], {
    width: WIDTH,
    height: HEIGHT,
    fonts,
    onNodeDetected: node => placed.push(node),
  })
  return placed
}

function expectInsideCanvas(placed: Placed[]) {
  const overflowing = placed.filter(n => n.top + n.height > HEIGHT || n.left + n.width > WIDTH)
  expect(overflowing.map(n => ({ type: n.type, text: n.textContent, bottom: n.top + n.height, right: n.left + n.width }))).toEqual([])
  const domain = placed.find(n => n.textContent === 'truemain.lol')
  expect(domain).toBeDefined()
}

const championCard: ChampionOgCard = {
  championId: 103,
  championName: 'Ahri',
  championIconUrl: null,
  stats: {
    position: 'MIDDLE',
    tier: 'S',
    winRate: 0.52,
    pickRate: 0.09,
    banRate: 0.22,
    games: 48_213,
    patch: '16.24',
    eloBracket: 'MASTER_PLUS',
  },
}

const truemainCard: TruemainOgCard = {
  riotId: 'Sheiden#1234',
  platformId: 'EUW1',
  ranked: { tier: 'CHALLENGER', division: 'I', leaguePoints: 1247, wins: 370, losses: 220, winRate: 0.63 },
  main: { championId: 24, championName: 'Jax', championIconUrl: null, games: 538, playRate: 0.91, isOtp: true },
  dedicationScore: 77,
}

registerEndpoint('/api/og/champion/103', () => championCard)
registerEndpoint('/api/og/champion/104', () => ({ ...championCard, championId: 104, stats: null }))
registerEndpoint('/api/og/truemain/Sheiden-1234', () => truemainCard)

describe('share cards stay inside the 1200×630 canvas', () => {
  it('the champion card, tiles and footer included', async () => {
    expectInsideCanvas(await layOut(ChampionCard, { championId: 103 }))
  })

  it('the champion card in its branded state, without tiles', async () => {
    expectInsideCanvas(await layOut(ChampionCard, { championId: 104 }))
  })

  it('the truemain card, tiles and footer included', async () => {
    expectInsideCanvas(await layOut(TruemainCard, { nameTag: 'Sheiden-1234' }))
  })

  it('the truemain card in its branded state, without tiles', async () => {
    expectInsideCanvas(await layOut(TruemainCard, {}))
  })
})
