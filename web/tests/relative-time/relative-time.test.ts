import { describe, expect, it } from 'vitest'
import { formatRelativeTime, formatShortAge } from '#common/utils/relative-time'

const NOW = new Date('2026-06-15T12:00:00Z')
const ago = (ms: number) => new Date(NOW.getTime() - ms).toISOString()

const MINUTE = 60_000
const HOUR = 60 * MINUTE
const DAY = 24 * HOUR

describe('formatRelativeTime', () => {
  it('picks the largest unit the gap fills', () => {
    expect(formatRelativeTime(ago(30_000), NOW)).toBe('30 seconds ago')
    expect(formatRelativeTime(ago(5 * MINUTE), NOW)).toBe('5 minutes ago')
    expect(formatRelativeTime(ago(8 * HOUR), NOW)).toBe('8 hours ago')
    expect(formatRelativeTime(ago(3 * DAY), NOW)).toBe('3 days ago')
    expect(formatRelativeTime(ago(14 * DAY), NOW)).toBe('2 weeks ago')
    expect(formatRelativeTime(ago(90 * DAY), NOW)).toBe('3 months ago')
    expect(formatRelativeTime(ago(800 * DAY), NOW)).toBe('2 years ago')
  })

  it('reads the nearest neighbours naturally', () => {
    expect(formatRelativeTime(ago(0), NOW)).toBe('now')
    expect(formatRelativeTime(ago(DAY), NOW)).toBe('yesterday')
  })

  it('formats a future time the same way, for clock skew', () => {
    expect(formatRelativeTime(ago(-2 * HOUR), NOW)).toBe('in 2 hours')
  })

  it('has a short form for a tight column', () => {
    expect(formatShortAge(ago(5 * HOUR), NOW)).toBe('5h ago')
    expect(formatShortAge(ago(DAY), NOW)).toBe('1d ago')
    expect(formatShortAge(ago(20 * DAY), NOW)).toBe('2w ago')
    expect(formatShortAge(ago(0), NOW)).toBe('now')
    expect(formatShortAge(ago(-HOUR), NOW)).toBe('now')
    expect(formatShortAge('not a date', NOW)).toBe('')
  })

  it('returns nothing for an unreadable timestamp', () => {
    expect(formatRelativeTime('not a date', NOW)).toBe('')
  })
})
