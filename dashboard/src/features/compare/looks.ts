/**
 * How the Periods of a Comparison are drawn, latest first, the same in every chart and table. Each has its own dashes and
 * its own marker, for a day with no line to either side, so colour is never all that tells two apart.
 */
export const looks = [
  { stroke: 'stroke-period-1', fill: 'fill-period-1', dashes: undefined, marker: 'M-3 0a3 3 0 1 0 6 0a3 3 0 1 0-6 0Z' },
  { stroke: 'stroke-period-2', fill: 'fill-period-2', dashes: '8 4', marker: 'M-3-3H3V3H-3Z' },
  { stroke: 'stroke-period-3', fill: 'fill-period-3', dashes: '1 4', marker: 'M0-4L4 3H-4Z' },
  { stroke: 'stroke-period-4', fill: 'fill-period-4', dashes: '10 4 1 4', marker: 'M0-4.5L4.5 0L0 4.5L-4.5 0Z' },
  { stroke: 'stroke-period-5', fill: 'fill-period-5', dashes: '4 3', marker: 'M-1.2-4H1.2V-1.2H4V1.2H1.2V4H-1.2V1.2H-4V-1.2H-1.2Z' },
]
