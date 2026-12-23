import { describe, expect, it } from 'vitest'
import type { EffectiveConfigurationProcessReadModel, EffectiveConfigurationValueReadModel } from '#site-shared/contract/api'
import { configurationSummary, filterConfiguration, isNonDefault } from '~/utils/configuration-filter'

function value(name: string, overrides: Partial<EffectiveConfigurationValueReadModel> = {}): EffectiveConfigurationValueReadModel {
  return { key: `Pipeline:${name}`, name, value: '1', valueLabel: null, origin: 'default', source: null, unit: 'none', notice: null, ...overrides }
}

const processes: EffectiveConfigurationProcessReadModel[] = [
  {
    processName: 'Api',
    environment: 'Production',
    version: null,
    capturedAtUtc: '2026-12-09T00:00:00Z',
    sections: [
      { name: 'Pipeline', title: 'Pipeline', description: '', values: [value('BatchSize'), value('MaxConcurrency', { origin: 'override', source: 'environment' })] },
      { name: 'Logs', title: 'Logs', description: '', values: [value('Target', { value: null, notice: 'Errors are not forwarded.' })] },
    ],
  },
  {
    processName: 'Ingestor',
    environment: 'Production',
    version: null,
    capturedAtUtc: '2026-12-09T00:00:00Z',
    sections: [
      { name: 'Pipeline', title: 'Pipeline', description: '', values: [value('OrphanRatio', { origin: 'derived' }), value('RetryCount')] },
    ],
  },
]

describe('configuration filter', () => {
  it('counts an override, a derived value and a notice as non-default', () => {
    expect(isNonDefault({ origin: 'default', notice: null })).toBe(false)
    expect(isNonDefault({ origin: 'override', notice: null })).toBe(true)
    expect(isNonDefault({ origin: 'derived', notice: null })).toBe(true)
    expect(isNonDefault({ origin: 'default', notice: 'Unset' })).toBe(true)
  })

  it('lists only the non-default values, dropping the sections they leave empty', () => {
    const shown = filterConfiguration(processes, { query: '', nonDefaultOnly: true })
    expect(shown.flatMap(p => p.sections.flatMap(s => s.values.map(v => `${p.processName}/${v.name}`))))
      .toEqual(['Api/MaxConcurrency', 'Api/Target', 'Ingestor/OrphanRatio'])
  })

  it('searches the key and the name, case-insensitively, and drops a process left empty', () => {
    expect(filterConfiguration(processes, { query: ' retry', nonDefaultOnly: false }).map(p => p.processName)).toEqual(['Ingestor'])
    expect(filterConfiguration(processes, { query: 'pipeline:batch', nonDefaultOnly: false })[0]!.sections[0]!.values.map(v => v.name)).toEqual(['BatchSize'])
    expect(filterConfiguration(processes, { query: 'batch', nonDefaultOnly: true })).toEqual([])
  })

  it('keeps everything with no filter set', () => {
    expect(filterConfiguration(processes, { query: '  ', nonDefaultOnly: false })).toEqual(processes)
  })

  it('summarises what runs differently in one line', () => {
    expect(configurationSummary(processes)).toBe('1 override · 1 derived · 1 notice')
    expect(configurationSummary([])).toBe('Every option runs on its default')
  })
})
