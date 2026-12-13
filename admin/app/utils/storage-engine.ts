// Engine labels for the Database panel's cards. Two engines can carry the same name
// (a Postgres table and a Mongo collection), so rows are keyed and labelled by engine
// rather than by name alone.
// Indexed as a loose record on purpose: an engine the API grows later should read
// as its own raw name rather than as an empty cell.
const ENGINE_LABELS: Record<string, string> = {
  postgres: 'Postgres',
  mongo: 'Mongo',
}

export function storageEngineLabel(engine: string): string {
  return ENGINE_LABELS[engine] ?? engine
}
