import { describe, expect, it } from 'vitest'
import { closeChampionSlugs } from '~~/shared/utils/champion-suggest'

/**
 * The unknown-champion page's suggestions (#2723): close enough to catch a
 * typo, strict enough never to offer three unrelated champions.
 */

const SLUGS = {
  103: 'ahri',
  11: 'masteryi',
  1: 'annie',
  266: 'aatrox',
  21: 'missfortune',
  238: 'zed',
}

const slugsOf = (segment: string) => closeChampionSlugs(segment, SLUGS).map(entry => entry.slug)

describe('closeChampionSlugs', () => {
  it('catches a one-letter typo', () => {
    expect(slugsOf('ahro')).toEqual(['ahri'])
    expect(slugsOf('zedd')).toEqual(['zed'])
  })

  it('ignores case and punctuation the way a visitor types a name', () => {
    expect(slugsOf('Master-Yii')).toEqual(['masteryi'])
  })

  it('ranks a slug starting with the typed segment first', () => {
    expect(slugsOf('miss')).toEqual(['missfortune'])
    expect(closeChampionSlugs('mastery', SLUGS)[0]).toEqual({ championId: 11, slug: 'masteryi' })
  })

  it('suggests nothing for a segment close to no champion', () => {
    expect(slugsOf('notachampion')).toEqual([])
    expect(slugsOf('zzz')).toEqual([])
    expect(slugsOf('---')).toEqual([])
  })

  it('caps the list and survives a missing map', () => {
    expect(closeChampionSlugs('a', { 1: 'a1', 2: 'a2', 3: 'a3', 4: 'a4' })).toHaveLength(3)
    expect(closeChampionSlugs('ahri', null)).toEqual([])
  })
})
