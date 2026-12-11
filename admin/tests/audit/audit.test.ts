import type { AuditEventReadModel } from '#site-shared/contract/api'
import { describe, expect, it } from 'vitest'
import { auditChips, auditTarget } from '~~/shared/utils/audit'

// The operator-action trail's target links and chips (#2288); the timeline, the History
// and the Audit page run in the app, `tests/nuxt/audit.test.ts`.

const event = (overrides: Partial<AuditEventReadModel> = {}): AuditEventReadModel => ({
  id: 'e1',
  timestampUtc: '2026-10-25T10:00:00Z',
  actor: 'operator',
  action: 'rename_persona',
  label: 'Renamed a known player',
  targetType: 'Persona',
  targetId: 'p1',
  metadata: { from: 'Caps', to: 'Caps (G2)', slug: 'caps' },
  ...overrides,
})

describe('auditTarget / auditChips', () => {
  it('links a known player, a conflict and a seed request where they live', () => {
    expect(auditTarget(event())).toEqual({ label: 'caps', to: '/known-players?player=p1' })
    expect(auditTarget(event({ targetType: 'PersonaAccountConflict', targetId: 'c 1', metadata: {} })))
      .toEqual({ label: 'conflict', to: '/known-players?status=resolved&conflict=c%201' })
    expect(auditTarget(event({ targetType: 'SeedRequest', metadata: { gameName: 'Faker', tagLine: 'KR1' } })))
      .toEqual({ label: 'Faker#KR1', to: '/accounts?view=seed' })
    expect(auditTarget(event({ targetType: 'SeedRequest', metadata: {} })).label).toBe('seed request')
    expect(auditTarget(event({ targetType: 'Persona', targetId: null, metadata: {} }))).toEqual({ label: 'known player', to: null })
    expect(auditTarget(event({ targetType: null }))).toEqual({ label: '', to: null })
    expect(auditTarget(event({ targetType: 'Other' }))).toEqual({ label: 'Other', to: null })
  })

  it('folds a rename into one chip and drops what the target already shows', () => {
    expect(auditChips(event())).toEqual([{ key: 'name', value: 'Caps → Caps (G2)' }])
    expect(auditChips(event({ metadata: { url: 'https://x.com/caps', slug: 'caps' } }))).toEqual([{ key: 'url', value: 'https://x.com/caps' }])
    expect(auditChips(event({ targetType: 'SeedRequest', metadata: { gameName: 'Faker', tagLine: 'KR1', platformId: 'KR' } })))
      .toEqual([{ key: 'platformId', value: 'KR' }])
    expect(auditChips(event({ targetType: 'SeedRequest', metadata: { gameName: 'Faker' } }))).toEqual([{ key: 'gameName', value: 'Faker' }])
  })
})
