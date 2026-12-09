import type {
  EffectiveConfigurationProcessReadModel,
  EffectiveConfigurationValueReadModel,
} from '#site-shared/contract/api'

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
  let overrides = 0
  let derived = 0
  let notices = 0
  for (const process of processes) {
    for (const section of process.sections) {
      for (const value of section.values) {
        if (value.origin === 'override') overrides++
        else if (value.origin === 'derived') derived++
        if (value.notice) notices++
      }
    }
  }
  const parts: string[] = []
  if (overrides > 0) parts.push(`${overrides} override${overrides === 1 ? '' : 's'}`)
  if (derived > 0) parts.push(`${derived} derived`)
  if (notices > 0) parts.push(`${notices} notice${notices === 1 ? '' : 's'}`)
  return parts.length > 0 ? parts.join(' · ') : 'Every option runs on its default'
}
