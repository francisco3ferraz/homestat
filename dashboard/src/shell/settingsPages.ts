// The pages under Settings, in sidebar order.
export const settingsPages = [
  { path: 'rooms', title: 'Rooms' },
  { path: 'persons', title: 'Persons' },
  { path: 'metrics', title: 'Metrics' },
  { path: 'status', title: 'System status' },
] as const

// Where Settings opens.
export const settingsHome = `/settings/${settingsPages[0].path}`
