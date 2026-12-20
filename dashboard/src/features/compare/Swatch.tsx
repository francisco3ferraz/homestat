import { looks } from './looks'

/** A short piece of a Period's line with its marker, as the key to the charts. */
export default function Swatch({ index }: { index: number }) {
  const { stroke, fill, dashes, marker } = looks[index]
  return (
    <svg viewBox="0 0 36 10" aria-hidden className="inline-block h-2.5 w-9 shrink-0">
      <line className={stroke} x1={1} x2={35} y1={5} y2={5} strokeWidth={2} strokeLinecap="round" strokeDasharray={dashes} />
      <path className={fill} d={marker} transform="translate(18 5)" />
    </svg>
  )
}
