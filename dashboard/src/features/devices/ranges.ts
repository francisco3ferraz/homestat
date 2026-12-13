const hour = 3_600_000

/** The ranges a Device's charts can show, as kept in the page's URL. */
export const ranges = [
  { value: '1h', span: hour },
  { value: '24h', span: 24 * hour },
  { value: '7d', span: 7 * 24 * hour },
  { value: '30d', span: 30 * 24 * hour },
]

/** The range a Device's page opens on. */
export const defaultRange = ranges[1]
