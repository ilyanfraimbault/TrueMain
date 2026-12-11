import { isChampionPosition, type ChampionPosition } from '#shared/utils/positions'

/** The radio group's value for "All positions": its items need a string (#2752). */
export const ANY_POSITION = 'any'

export interface RolePickerRadioItem {
  value: string
  label: string
  iconUrl: string
}

/**
 * The single-choice strip's radios, in the strip's order: "All positions" first
 * when `allIconUrl` is given, then each offered position.
 */
export function rolePickerRadioItems(
  options: ReadonlyArray<{ value: ChampionPosition, label: string, iconUrl: string }>,
  allIconUrl: string | null,
): RolePickerRadioItem[] {
  return [
    ...(allIconUrl === null ? [] : [{ value: ANY_POSITION, label: 'All positions', iconUrl: allIconUrl }]),
    ...options.map(({ value, label, iconUrl }) => ({ value, label, iconUrl })),
  ]
}

/** The position a checked radio stands for; `null` for "All positions" (the RolePicker contract). */
export function positionFromRadio(value: unknown): ChampionPosition | null {
  return isChampionPosition(value) ? value : null
}
