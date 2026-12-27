/**
 * The one source for a game's result colours — blue for a win, red for a loss —
 * shared by the match row (wash, result label, and the edge mark where the label
 * is hidden) and the match detail
 * (team headers, the selected player's chip) and the matchup spread's strip,
 * losses on its left and wins on its right. These name *which side won*, not a
 * measurement: a stat that is good or bad reads on the `--color-data-*` axis
 * (`rate-tone.ts`) instead. The hues are the `--color-result-win` / `--color-result-loss`
 * tokens of `theme.css`, never raw Tailwind colours. Class strings are written
 * out in full so Tailwind's static scan generates them.
 */
export interface ResultTone {
  /** Long label: the row and the team headers. */
  label: 'Victory' | 'Defeat'
  /** Short label: the selected player's chip. */
  short: 'Win' | 'Loss'
  /** Text colour of the result label. */
  text: string
  /** Fill of the row's edge mark. */
  edge: string
  /** The row's wash, strongest at its left and never quite gone at its right (pair with `bg-linear-to-r`). 20 % is the ceiling: past it the result label and the muted text drop under AA. */
  wash: string
  /** The band behind a team's header in the scoreboard. */
  band: string
  /** Fill of a bar that belongs to that team. */
  bar: string
  /** Tinted chip: fill and text together. */
  chip: string
}

const WIN: ResultTone = {
  label: 'Victory',
  short: 'Win',
  text: 'text-result-win',
  edge: 'bg-result-win',
  wash: 'from-result-win/20 via-result-win/12 to-result-win/5',
  band: 'bg-linear-to-r from-result-win/20 to-result-win/5',
  bar: 'bg-linear-to-r from-result-win/55 to-result-win',
  chip: 'bg-result-win/15 text-result-win',
}

const LOSS: ResultTone = {
  label: 'Defeat',
  short: 'Loss',
  text: 'text-result-loss',
  edge: 'bg-result-loss',
  wash: 'from-result-loss/19 via-result-loss/11 to-result-loss/5',
  band: 'bg-linear-to-r from-result-loss/19 to-result-loss/5',
  bar: 'bg-linear-to-r from-result-loss/55 to-result-loss',
  chip: 'bg-result-loss/15 text-result-loss',
}

export function resultTone(win: boolean): ResultTone {
  return win ? WIN : LOSS
}

/**
 * Loss-to-win wash across a strip read left to right (the matchup spread): the
 * same red and blue as a row's wash, fading through nothing at the centre.
 */
export const RESULT_SPREAD_WASH = 'bg-linear-to-r from-result-loss/12 via-transparent to-result-win/12'
