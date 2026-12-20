/** The span a chart's vertical axis covers, with some room above and below the values. */
export function paddedDomain(values: number[]): [number, number] {
  const lo = Math.min(...values)
  const hi = Math.max(...values)
  if (lo === hi) return [lo - 1, hi + 1]
  const pad = (hi - lo) * 0.1
  return [lo - pad, hi + pad]
}

/** Round-numbered ticks (steps of 1, 2 or 5 times a power of ten) inside the domain. */
export function niceTicks(lo: number, hi: number) {
  const rough = (hi - lo) / 4
  const power = 10 ** Math.floor(Math.log10(rough))
  const step = [1, 2, 5, 10].map((m) => m * power).find((s) => s >= rough)!
  const ticks = []
  for (let v = Math.ceil(lo / step) * step; v <= hi; v += step) ticks.push(Number(v.toFixed(10)))
  return ticks
}

/** Near either edge the tooltip hangs inward, so it never runs off the chart. */
export function tooltipPosition(at: number) {
  const shift = at < 0.25 ? 0 : at > 0.75 ? -100 : -50
  return { left: `${at * 100}%`, transform: `translateX(${shift}%)` }
}
