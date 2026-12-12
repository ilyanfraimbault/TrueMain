import type {
  EffectiveConfigurationProcessReadModel,
  EffectiveConfigurationValueReadModel,
} from '#site-shared/contract/api'
import { formatCountOf } from '~~/shared/utils/format'

// The `/configuration` page's filter and summary (#2728). The page exists to answer
// "what runs differently from the default?", so a value is worth showing on its own
// when it is not the default (an override, a derived value) or carries a notice.

type Value = Pick<EffectiveConfigurationValueReadModel, 'key' | 'name' | 'origin' | 'notice'>

/** True for an override, a derived value, or a value with a notice. */
export function isNonDefault(value: Pick<Value, 'origin' | 'notice'>): boolean {
  return value.origin !== 'default' || !!value.notice
}

export interface ConfigurationFilter {
  /** Matched against the full key and the name, case-insensitively. Blank matches all. */
  query: string
  nonDefaultOnly: boolean
}

/**
 * The processes with only the values the filter keeps; a section left empty is dropped,
 * and so is a process left with no section.
 */
export function filterConfiguration<P extends EffectiveConfigurationProcessReadModel>(
  processes: readonly P[],
  { query, nonDefaultOnly }: ConfigurationFilter,
): P[] {
  const needle = query.trim().toLowerCase()
  if (!needle && !nonDefaultOnly) {
    return [...processes]
  }
  const keep = (value: Value) =>
    (!nonDefaultOnly || isNonDefault(value))
    && (!needle || value.key.toLowerCase().includes(needle) || value.name.toLowerCase().includes(needle))
  return processes
    .map(process => ({
      ...process,
      sections: process.sections
        .map(section => ({ ...section, values: section.values.filter(keep) }))
        .filter(section => section.values.length > 0),
    }))
    .filter(process => process.sections.length > 0)
}

/** "3 overrides · 1 derived · 1 notice" over every process, or a plain line when all are defaults. */
export function configurationSummary(processes: readonly EffectiveConfigurationProcessReadModel[]): string {
  const values = processes.flatMap(process => process.sections.flatMap(section => section.values))
  const overrides = values.filter(value => value.origin === 'override').length
  const derived = values.filter(value => value.origin === 'derived').length
  const notices = values.filter(value => !!value.notice).length
  const parts: string[] = []
  if (overrides > 0) parts.push(formatCountOf(overrides, 'override'))
  if (derived > 0) parts.push(`${derived} derived`)
  if (notices > 0) parts.push(formatCountOf(notices, 'notice'))
  return parts.length > 0 ? parts.join(' · ') : 'Every option runs on its default'
}
