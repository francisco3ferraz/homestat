import { expect, test, type Locator, type Page } from '@playwright/test'
import { daysIn, monthsAgo, seedPast } from './past.ts'

const attic = 'Compare attic'
const cellar = 'Compare cellar'
// The keys sort before every simulated Metric, so the page opens on the first.
const warmth = 'a_compare_1'
const damp = 'a_compare_2'
const once = 'a_compare_3'
const latest = monthsAgo(1)
const yearEarlier = monthsAgo(13)

const at = (room: string, metric: string, month: string, day: number, time: string, value: number) => ({
  room,
  metric,
  month,
  day,
  time,
  value,
})

seedPast({
  rooms: [attic, cellar],
  metrics: {
    [warmth]: { name: 'Compare warmth', unit: '°C' },
    [damp]: { name: 'Compare damp', unit: '%' },
    [once]: { name: 'Compare once', unit: '°C' },
  },
  readings: [
    // Hours averaging 21, 24 and 19.5, so 21.5 over the month; by Reading it would be 21.4.
    at(attic, warmth, latest, 1, '12:10', 20),
    at(attic, warmth, latest, 1, '12:20', 22),
    at(attic, warmth, latest, 1, '13:10', 24),
    at(attic, warmth, latest, 3, '12:10', 19.5),
    at(attic, warmth, yearEarlier, 1, '12:10', 20),
    at(attic, warmth, yearEarlier, 2, '12:10', 18),
    at(attic, warmth, monthsAgo(2), 1, '12:10', 23),
    at(attic, warmth, monthsAgo(3), 1, '12:10', 21.5),
    at(attic, warmth, monthsAgo(4), 1, '12:10', 20),
    at(attic, warmth, monthsAgo(5), 1, '12:10', 20),
    at(cellar, warmth, latest, 1, '12:10', 10),
    at(attic, damp, latest, 1, '12:10', 50),
    at(attic, damp, monthsAgo(3), 1, '12:10', 60),
    at(attic, once, latest, 1, '12:10', 20),
  ],
})

// As the dashboard names a month, in the browser's language.
const named = (month: string) =>
  new Date(`${month}-01T00:00Z`).toLocaleDateString('en-US', { month: 'long', year: 'numeric', timeZone: 'UTC' })
const room = (page: Page, name: string) => page.getByRole('region', { name, exact: true })
const row = (page: Page, inRoom: string, month: string) =>
  room(page, inRoom)
    .getByRole('table', { name: 'Figures' })
    .getByRole('row')
    .filter({ has: page.getByRole('rowheader', { name: named(month) }) })
const month = (page: Page, value: string) => page.getByRole('group', { name: /^Months/ }).getByRole('checkbox', { name: named(value) })
const roomChoice = (page: Page, name: string) => page.getByRole('group', { name: 'Rooms' }).getByRole('checkbox', { name })
const metric = (page: Page) => page.getByRole('combobox', { name: 'Metric' })

// A choice shows once the URL has it, a moment after the click, which check() and uncheck() don't wait for.
async function pick(choice: Locator, checked = true) {
  await choice.click()
  await expect(choice).toBeChecked({ checked })
}

test('Compare opens on the latest finished month against the same one a year earlier, for every Room with the Metric', async ({ page }) => {
  await page.goto('/')
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'Compare' }).click()
  await expect(page).toHaveURL(/\/compare$/)
  await expect(page.getByRole('heading', { name: 'Compare', level: 1 })).toBeVisible()
  await expect(metric(page)).toHaveValue(warmth)

  await expect(row(page, attic, latest).getByRole('cell')).toHaveText(['21.5 °C', '19.5 °C', '24 °C', '—', `2 of ${daysIn(latest)} days`])
  await expect(row(page, attic, yearEarlier).getByRole('cell')).toHaveText([
    '19 °C',
    '18 °C',
    '20 °C',
    '2.5 °C lower',
    `2 of ${daysIn(yearEarlier)} days`,
  ])
  // A Room without Readings in one of the months still shows it.
  await expect(row(page, cellar, latest).getByRole('cell')).toHaveText(['10 °C', '10 °C', '10 °C', '—', `1 of ${daysIn(latest)} days`])
  await expect(row(page, cellar, yearEarlier).getByRole('cell')).toHaveText(['—', '—', '—', '—', `0 of ${daysIn(yearEarlier)} days`])

  await expect(roomChoice(page, attic)).toBeChecked()
  await expect(roomChoice(page, cellar)).toBeChecked()
  // The month under way isn't offered, and neither are yes/no Metrics.
  await expect(month(page, latest)).toBeChecked()
  await expect(month(page, monthsAgo(0))).toHaveCount(0)
  await expect(metric(page).getByRole('option', { name: 'Humidity' })).toHaveCount(1)
  await expect(metric(page).getByRole('option', { name: 'Motion' })).toHaveCount(0)
})

test('the Metric, Rooms and months chosen are kept in the URL, through a reload and back', async ({ page }) => {
  await page.goto('/compare')
  await pick(month(page, monthsAgo(2)))
  await expect(row(page, attic, monthsAgo(2)).getByRole('cell').nth(3)).toHaveText('1.5 °C higher')
  await pick(month(page, monthsAgo(3)))
  await expect(row(page, attic, monthsAgo(3)).getByRole('cell').nth(3)).toHaveText('the same')
  await pick(month(page, yearEarlier), false)
  await expect(row(page, attic, yearEarlier)).toHaveCount(0)
  await pick(roomChoice(page, cellar), false)
  await expect(room(page, cellar)).toHaveCount(0)
  // The last Room stays.
  await expect(roomChoice(page, attic)).toBeDisabled()

  await page.reload()
  await expect(room(page, attic).getByRole('table', { name: 'Figures' }).getByRole('rowheader')).toHaveText([
    named(latest),
    named(monthsAgo(2)),
    named(monthsAgo(3)),
  ])
  await expect(room(page, cellar)).toHaveCount(0)
  await expect(roomChoice(page, cellar)).not.toBeChecked()

  await page.goBack()
  await expect(room(page, cellar)).toBeVisible()
})

test('each Room’s chart draws a line per month on one scale, and shows every month’s value for the day pointed at', async ({ page }) => {
  await page.goto('/compare')
  const chart = (inRoom: string) =>
    room(page, inRoom).getByRole('img', { name: `Average of each day in ${named(latest)}, ${named(yearEarlier)}.` })
  // The latest month's two days have one without Readings between them, so only the year earlier's are joined.
  await expect(chart(attic).locator('polyline')).toHaveCount(1)
  await expect(chart(cellar).locator('polyline')).toHaveCount(0)
  // The attic is at 18 to 22.5 °C and the cellar at 10 °C.
  for (const name of [attic, cellar])
    for (const tick of ['10', '15', '20']) await expect(chart(name).getByText(tick, { exact: true }).first()).toBeVisible()
  const heightOf = async (name: string) => (await chart(name).getByText('15', { exact: true }).first().boundingBox())!.y
  const top = async (name: string) => (await chart(name).boundingBox())!.y
  expect((await heightOf(attic)) - (await top(attic))).toBeCloseTo((await heightOf(cellar)) - (await top(cellar)), 0)

  const box = (await chart(attic).boundingBox())!
  // Day 1 is where the plot starts, 44 of the chart's 720 units across; day 3 is two days further on.
  const pointAt = (day: number) =>
    chart(attic).hover({ position: { x: ((44 + ((day - 1) * 664) / 30) / 720) * box.width, y: box.height / 2 } })
  const months = room(page, attic).getByRole('tooltip').getByRole('listitem')
  await pointAt(1)
  await expect(months).toHaveText([`${named(latest)}22.5 °C`, `${named(yearEarlier)}20 °C`])
  await pointAt(3)
  await expect(months).toHaveText([`${named(latest)}19.5 °C`, `${named(yearEarlier)}no Readings`])

  await room(page, attic).getByText('Show as table').click()
  const days = room(page, attic).getByRole('table', { name: 'Average of each day' }).getByRole('row')
  await expect(days.nth(1).getByRole('cell')).toHaveText(['22.5 °C', '20 °C'])
  await expect(days.nth(2).getByRole('cell')).toHaveText(['no Readings', '18 °C'])
  await expect(days.nth(3).getByRole('cell')).toHaveText(['19.5 °C', 'no Readings'])
})

test('without Readings a year earlier it opens on the latest month before instead', async ({ page }) => {
  await page.goto('/compare')
  await metric(page).selectOption({ label: 'Compare damp' })
  await expect(page).toHaveURL(new RegExp(`metric=${damp}`))
  await expect(row(page, attic, latest).getByRole('cell').first()).toHaveText('50%')
  await expect(row(page, attic, monthsAgo(3)).getByRole('cell').nth(3)).toHaveText('10 points higher')
  await expect(roomChoice(page, cellar)).toHaveCount(0)

  await page.reload()
  await expect(metric(page)).toHaveValue(damp)
  await expect(row(page, attic, latest).getByRole('cell').first()).toHaveText('50%')
})

test('no sixth month can be picked, and no fewer than two', async ({ page }) => {
  await page.goto('/compare')
  await expect(month(page, latest)).toBeDisabled()
  await expect(month(page, yearEarlier)).toBeDisabled()

  for (const ago of [2, 3, 4]) await pick(month(page, monthsAgo(ago)))
  await expect(month(page, monthsAgo(5))).toBeDisabled()
  await expect(month(page, latest)).toBeEnabled()
  await expect(room(page, attic).getByRole('table', { name: 'Figures' }).getByRole('rowheader')).toHaveCount(5)

  await pick(month(page, yearEarlier), false)
  await expect(month(page, monthsAgo(5))).toBeEnabled()
})

test('with fewer than two months to compare the page says so', async ({ page }) => {
  await page.goto(`/compare?metric=${once}`)
  await expect(page.getByText('Compare once needs Readings in two finished months before they can be compared.')).toBeVisible()
  await expect(page.getByRole('table')).toHaveCount(0)
})
