/** A plain outlined button, the dashboard's ordinary action. */
export const button = 'rounded-lg border border-line bg-card px-3 py-1 text-sm hover:bg-sunk disabled:opacity-50'

/** The one action a form or view is for, filled in the ink colour. */
export const primaryButton =
  'rounded-lg bg-accent px-3 py-1 text-sm font-medium text-on-accent transition-opacity duration-150 hover:opacity-85 active:scale-[.98] disabled:opacity-50'

/** An action that removes something, red only on hover so status stays the loudest colour on screen. */
export const dangerButton = `${button} hover:border-fire/50 hover:text-fire`
