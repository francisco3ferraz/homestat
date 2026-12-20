import { expect, test, type Locator, type Page } from '@playwright/test'
import { daysIn, daysSince, monthsAgo, seasonsAgo, seedPast, yearsAgo } from './past.ts'

const attic = 'Compare attic'
const cellar = 'Compare cellar'
// The keys sort before every simulated Metric, so the page opens on the first.
const warmth = 'a_compare_1'
const damp = 'a_compare_2'
const once = 'a_compare_3'
const current = 'a_compare_4'
const seasonal = 'a_compare_5'
const yearly = 'a_compare_6'
const movement = 'a_compare_9'
const latest = monthsAgo(1)
const yearEarlier = monthsAgo(13)
const underWay = monthsAgo(0)
const daysCompleted = daysSince(underWay)
// The two latest finished months of 31 days, so the month under way has never completed as many days as they have.
const [long, longBefore] = Array.from({ length: 11 }, (_, i) => monthsAgo(i + 1)).filter((m) => daysIn(m) === 31)
const season = seasonsAgo(1)
const seasonBefore = seasonsAgo(2)
const seasonYearEarlier = seasonsAgo(5)
const year = yearsAgo(1)
const yearBefore = yearsAgo(2)
// The Season and the year under way, each with the same one a year earlier and a Metric read on the first day of both.
const longUnderWay = [
  {
    heading: 'Seasons',
    one: 'Season',
    metric: 'a_compare_7',
    name: 'Compare this season',
    now: { name: seasonsAgo(0).name, start: seasonsAgo(0).months[0] },
    before: { name: seasonsAgo(4).name, start: seasonsAgo(4).months[0] },
  },
  {
    heading: 'Years',
    one: 'year',
    metric: 'a_compare_8',
    name: 'Compare this year',
    now: { name: yearsAgo(0), start: `${yearsAgo(0)}-01` },
    before: { name: year, start: `${year}-01` },
  },
]

const at = (room: string, metric: string, month: string, day: number, time: string, value: number | boolean) => ({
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
    [current]: { name: 'Compare current', unit: '°C' },
    [seasonal]: { name: 'Compare seasonal', unit: '°C' },
    [yearly]: { name: 'Compare yearly', unit: '°C' },
    ...Object.fromEntries(longUnderWay.map((p) => [p.metric, { name: p.name, unit: '°C' }])),
    [movement]: { name: 'Compare movement' },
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
    // Today's Reading never counts; on the first of a month it is the only one.
    at(attic, current, underWay, daysCompleted + 1, '00:10', 40),
    ...(daysCompleted > 0 ? [at(attic, current, underWay, 1, '12:10', 20)] : []),
    at(attic, current, long, 1, '12:10', 18),
    at(attic, current, long, 31, '12:10', 30),
    at(attic, current, longBefore, 1, '12:10', 25),
    // Hours averaging 20 over the Season; averaging its days would give 18.5.
    at(attic, seasonal, season.months[0], 1, '12:10', 20),
    at(attic, seasonal, season.months[0], 1, '13:10', 26),
    at(attic, seasonal, season.months[2], 1, '12:10', 14),
    at(attic, seasonal, seasonYearEarlier.months[1], 1, '12:10', 21),
    at(attic, seasonal, seasonBefore.months[0], 1, '12:10', 30),
    // Hours averaging 20 over January, where averaging its days would give 22.5, and 18 over the year, where averaging
    // its months would give 16.
    at(attic, yearly, `${year}-01`, 1, '12:10', 10),
    at(attic, yearly, `${year}-01`, 1, '13:10', 20),
    at(attic, yearly, `${year}-01`, 2, '12:10', 30),
    at(attic, yearly, `${year}-03`, 1, '12:10', 12),
    at(attic, yearly, `${yearBefore}-03`, 1, '12:10', 15),
    ...longUnderWay.flatMap((p) => [at(attic, p.metric, p.now.start, 1, '00:10', 20), at(attic, p.metric, p.before.start, 1, '00:10', 18)]),
    // Hours 50%, 100%, 100% and 0% yes, so 62.5% over the month; by Reading it would be 60%, by day 41.7%.
    at(attic, movement, latest, 1, '12:10', true),
    at(attic, movement, latest, 1, '12:20', false),
    at(attic, movement, latest, 1, '13:10', true),
    at(attic, movement, latest, 1, '14:10', true),
    at(attic, movement, latest, 3, '12:10', false),
    at(attic, movement, monthsAgo(2), 1, '12:10', true),
    at(attic, movement, monthsAgo(2), 1, '12:20', false),
    at(attic, movement, monthsAgo(2), 1, '12:30', false),
    at(attic, movement, monthsAgo(2), 1, '12:40', false),
    at(attic, movement, yearEarlier, 1, '12:10', false),
    at(cellar, movement, latest, 1, '12:10', true),
  ],
})

// As the dashboard names a month, in the browser's language.
const named = (month: string) =>
  new Date(`${month}-01T00:00Z`).toLocaleDateString('en-US', { month: 'long', year: 'numeric', timeZone: 'UTC' })
const room = (page: Page, name: string) => page.getByRole('region', { name, exact: true })
const figuresOf = (page: Page, inRoom: string, period: string) =>
  room(page, inRoom)
    .getByRole('table', { name: 'Figures' })
    .getByRole('row')
    .filter({ has: page.getByRole('rowheader', { name: period }) })
const row = (page: Page, inRoom: string, month: string) => figuresOf(page, inRoom, named(month))
const kind = (page: Page, name: string) => page.getByRole('radiogroup', { name: 'Compare by' }).getByRole('radio', { name })
const month = (page: Page, value: string) => page.getByRole('group', { name: /^Months/ }).getByRole('checkbox', { name: named(value) })
const roomChoice = (page: Page, name: string) => page.getByRole('group', { name: 'Rooms' }).getByRole('checkbox', { name })
const metric = (page: Page) => page.getByRole('combobox', { name: 'Metric' })

// A choice shows once the URL has it, a moment after the click, which check() and uncheck() don't wait for.
async function pick(choice: Locator, checked = true) {
  await choice.click()
  await expect(choice).toBeChecked({ checked })
}

test('while a month is under way the figures cover the days it has completed, and finished months are drawn in full', async ({ page }) => {
  await page.goto(`/compare?metric=${current}`)
  const figures = room(page, attic).getByRole('table', { name: 'Figures' })
  if (daysCompleted > 0) {
    await expect(month(page, underWay)).toBeChecked()
    await expect(month(page, long)).toBeChecked()
    const days = daysCompleted === 1 ? 'day' : `${daysCompleted} days`
    await expect(
      page.getByText(`${named(underWay)} is still under way, so the figures cover only the first ${days} of each month.`),
    ).toBeVisible()
    const covered = `1 of ${daysCompleted} ${daysCompleted === 1 ? 'day' : 'days'}`
    await expect(row(page, attic, underWay).getByRole('cell')).toHaveText(['20 °C', '20 °C', '20 °C', '—', covered])
    await expect(row(page, attic, long).getByRole('cell')).toHaveText(['18 °C', '18 °C', '18 °C', '2 °C lower', covered])
  } else {
    // A month that started today is never what the page opens on.
    await expect(month(page, underWay)).not.toBeChecked()
    await expect(row(page, attic, long).getByRole('cell').first()).toHaveText('24 °C')
    await expect(row(page, attic, longBefore).getByRole('cell').first()).toHaveText('25 °C')
    await pick(month(page, underWay))
    await pick(month(page, longBefore), false)
    await expect(page.getByText(`${named(underWay)} started today, so there are no figures until its first day is over.`)).toBeVisible()
    await expect(figures).toHaveCount(0)
  }

  await room(page, attic).getByText('Show as table').click()
  const days = room(page, attic).getByRole('table', { name: 'Average of each day' }).getByRole('row')
  await expect(days.nth(1).getByRole('cell')).toHaveText([daysCompleted > 0 ? '20 °C' : 'not over yet', '18 °C'])
  await expect(
    days
      .nth(daysCompleted + 1)
      .getByRole('cell')
      .first(),
  ).toHaveText('not over yet')
  await expect(days.nth(31).getByRole('cell').nth(1)).toHaveText('30 °C')
})

test('Compare opens on the latest month against the same one a year earlier, for every Room with the Metric', async ({ page }) => {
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
  // The month under way isn't offered without Readings.
  await expect(month(page, latest)).toBeChecked()
  await expect(month(page, underWay)).toHaveCount(0)
  await expect(page.getByText('still under way')).toHaveCount(0)
  await expect(metric(page).getByRole('option', { name: 'Humidity' })).toHaveCount(1)
  await expect(metric(page).getByRole('option', { name: 'Motion' })).toHaveCount(1)
})

test('a yes/no Metric is compared by its percentage of yes, without a minimum or maximum', async ({ page }) => {
  await page.goto(`/compare?metric=${movement}`)
  await expect(room(page, attic).getByRole('table', { name: 'Figures' }).getByRole('columnheader')).toHaveText([
    'month',
    'Percentage of yes',
    `Against ${named(latest)}`,
    'With Readings',
  ])
  await expect(row(page, attic, latest).getByRole('cell')).toHaveText(['62.5%', '—', `2 of ${daysIn(latest)} days`])
  await expect(row(page, attic, yearEarlier).getByRole('cell')).toHaveText(['0%', '62.5 points lower', `1 of ${daysIn(yearEarlier)} days`])
  await expect(row(page, cellar, latest).getByRole('cell')).toHaveText(['100%', '—', `1 of ${daysIn(latest)} days`])

  // The cellar alone is always at 100%, so its chart has the attic's 0% only if they share a scale, which ends at both.
  const chart = (inRoom: string) =>
    room(page, inRoom).getByRole('img', { name: `Percentage of yes in each day in ${named(latest)}, ${named(yearEarlier)}.` })
  for (const name of [attic, cellar]) await expect(chart(name).getByText(/%$/)).toHaveText(['0%', '50%', '100%'])

  const box = (await chart(attic).boundingBox())!
  // Day 1 is where the plot starts, 44 of the chart's 720 units across.
  await chart(attic).hover({ position: { x: (44 / 720) * box.width, y: box.height / 2 } })
  await expect(room(page, attic).getByRole('tooltip').getByRole('listitem')).toHaveText([
    `${named(latest)}83.3%`,
    `${named(yearEarlier)}0%`,
  ])

  await room(page, attic).getByText('Show as table').click()
  const days = room(page, attic).getByRole('table', { name: 'Percentage of yes in each day' }).getByRole('row')
  await expect(days.nth(1).getByRole('cell')).toHaveText(['83.3%', '0%'])
  await expect(days.nth(2).getByRole('cell')).toHaveText(['no Readings', 'no Readings'])
  await expect(days.nth(3).getByRole('cell')).toHaveText(['0%', 'no Readings'])
})

test('switching between a numeric and a yes/no Metric keeps the months that have Readings for it, if two remain', async ({ page }) => {
  const periods = room(page, attic).getByRole('table', { name: 'Figures' }).getByRole('rowheader')
  await page.goto('/compare')
  for (const ago of [2, 3]) await pick(month(page, monthsAgo(ago)))
  await pick(month(page, yearEarlier), false)
  await expect(periods).toHaveText([named(latest), named(monthsAgo(2)), named(monthsAgo(3))])

  await metric(page).selectOption({ label: 'Compare movement' })
  await expect(periods).toHaveText([named(latest), named(monthsAgo(2))])
  await expect(row(page, attic, monthsAgo(2)).getByRole('cell').first()).toHaveText('25%')
  await expect(row(page, attic, monthsAgo(2)).getByRole('cell').nth(1)).toHaveText('37.5 points lower')

  await metric(page).selectOption({ label: 'Compare warmth' })
  await expect(row(page, attic, monthsAgo(2)).getByRole('cell').first()).toHaveText('23 °C')
  await pick(month(page, latest), false)
  // Only one of these two has yes/no Readings, so the Metric opens on its own months.
  await metric(page).selectOption({ label: 'Compare movement' })
  await expect(periods).toHaveText([named(latest), named(yearEarlier)])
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

test('Seasons are compared day by day, and the kind is kept in the URL', async ({ page }) => {
  await page.goto(`/compare?metric=${seasonal}`)
  await expect(kind(page, 'Months')).toBeChecked()
  await pick(kind(page, 'Seasons'))
  await expect(page).toHaveURL(/kind=seasons/)

  // Like months, they open on the latest against the same one a year earlier.
  const figures = (name: string) => figuresOf(page, attic, name).getByRole('cell')
  const daysOf = (months: string[]) => months.reduce((days, m) => days + daysIn(m), 0)
  await expect(figures(season.name)).toHaveText(['20 °C', '14 °C', '26 °C', '—', `2 of ${daysOf(season.months)} days`])
  await expect(figures(seasonYearEarlier.name)).toHaveText([
    '21 °C',
    '21 °C',
    '21 °C',
    '1 °C higher',
    `1 of ${daysOf(seasonYearEarlier.months)} days`,
  ])

  // Any other Season can join them.
  await pick(page.getByRole('group', { name: /^Seasons/ }).getByRole('checkbox', { name: seasonBefore.name }))
  await expect(figures(seasonBefore.name).nth(3)).toHaveText('10 °C higher')

  await page.reload()
  await expect(kind(page, 'Seasons')).toBeChecked()
  await expect(room(page, attic).getByRole('table', { name: 'Figures' }).getByRole('rowheader')).toHaveText([
    season.name,
    seasonBefore.name,
    seasonYearEarlier.name,
  ])
  await room(page, attic).getByText('Show as table').click()
  const days = room(page, attic).getByRole('table', { name: 'Average of each day' }).getByRole('row')
  await expect(days.nth(1).getByRole('cell').first()).toHaveText('23 °C')
  await expect(
    days
      .nth(daysOf(season.months.slice(0, 2)) + 1)
      .getByRole('cell')
      .first(),
  ).toHaveText('14 °C')
})

test('years are compared month by month', async ({ page }) => {
  await page.goto(`/compare?metric=${yearly}`)
  await pick(kind(page, 'Years'))

  const daysOf = (inYear: string) => 337 + daysIn(`${inYear}-02`)
  await expect(figuresOf(page, attic, year).getByRole('cell')).toHaveText(['18 °C', '10 °C', '30 °C', '—', `3 of ${daysOf(year)} days`])
  await expect(figuresOf(page, attic, yearBefore).getByRole('cell')).toHaveText([
    '15 °C',
    '15 °C',
    '15 °C',
    '3 °C lower',
    `1 of ${daysOf(yearBefore)} days`,
  ])

  await expect(room(page, attic).getByRole('img', { name: `Average of each month in ${year}, ${yearBefore}.` })).toBeVisible()
  await room(page, attic).getByText('Show as table').click()
  const months = room(page, attic).getByRole('table', { name: 'Average of each month' })
  await expect(months.getByRole('row', { name: /^January/ }).getByRole('cell')).toHaveText(['20 °C', 'no Readings'])
  await expect(months.getByRole('row', { name: /^March/ }).getByRole('cell')).toHaveText(['12 °C', '15 °C'])
  await expect(months.getByRole('rowheader')).toHaveCount(12)
})

for (const { heading, one, metric, name, now, before } of longUnderWay)
  test(`while a ${one} is under way the figures cover the days it has completed`, async ({ page }) => {
    await page.goto(`/compare?metric=${metric}`)
    await pick(kind(page, heading))
    const over = daysSince(now.start)
    if (over === 0) {
      // With the one that started today passed over, only the year earlier is left.
      await expect(page.getByText(`${name} needs Readings before today in two ${one}s before they can be compared.`)).toBeVisible()
      return
    }
    const days = over === 1 ? 'day' : `${over} days`
    await expect(
      page.getByText(`${now.name} is still under way, so the figures cover only the first ${days} of each ${one}.`),
    ).toBeVisible()
    const covered = `1 of ${over} ${over === 1 ? 'day' : 'days'}`
    await expect(figuresOf(page, attic, now.name).getByRole('cell')).toHaveText(['20 °C', '20 °C', '20 °C', '—', covered])
    await expect(figuresOf(page, attic, before.name).getByRole('cell')).toHaveText(['18 °C', '18 °C', '18 °C', '2 °C lower', covered])
  })

test('with fewer than two Periods to compare the page says so', async ({ page }) => {
  await page.goto(`/compare?metric=${once}&kind=years`)
  await expect(page.getByText('Compare once needs Readings before today in two years before they can be compared.')).toBeVisible()
  await kind(page, 'Months').click()
  await expect(page.getByText('Compare once needs Readings before today in two months before they can be compared.')).toBeVisible()
  await expect(page.getByRole('table')).toHaveCount(0)
})
