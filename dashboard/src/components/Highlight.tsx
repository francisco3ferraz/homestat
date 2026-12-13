import { useLayoutEffect, useRef } from 'react'
import { ease, reducedMotion } from '../lib/motion'

type Box = { x: number; y: number; width: number; height: number }
type Claim = { box: Box; owner: HTMLElement | null }

// Where each group's highlight last was, so the next one to mount in that group knows where to slide from.
const claims = new Map<string, Claim>()

// Relative to the group's container, so the box stays true when the page scrolls or the container moves. Measured on
// the item the highlight fills rather than on the highlight, whose box is skewed while it slides.
function boxOf(element: HTMLElement): Box {
  const box = element.parentElement!.getBoundingClientRect()
  const root = element.closest('[data-highlight-root]')?.getBoundingClientRect() ?? { left: 0, top: 0 }
  return { x: box.left - root.left, y: box.top - root.top, width: box.width, height: box.height }
}

function slide(element: HTMLElement, from: Box, to: Box) {
  if (!to.width || !to.height) return
  const dx = from.x - to.x
  const dy = from.y - to.y
  const sx = from.width / to.width
  const sy = from.height / to.height
  if (Math.abs(dx) < 0.5 && Math.abs(dy) < 0.5 && Math.abs(sx - 1) < 0.01 && Math.abs(sy - 1) < 0.01) return
  element.animate(
    [
      { transformOrigin: '0 0', transform: `translate(${dx}px, ${dy}px) scale(${sx}, ${sy})` },
      { transformOrigin: '0 0', transform: 'none' },
    ],
    { duration: 300, easing: ease },
  )
}

// The highlight behind the selected item of a group: only the selected item renders one, inside it and before its
// label, which must be positioned to stay on top. When the selection moves, the new highlight starts from the old
// one's box and slides into its own. A view transition would do this with less code, but it draws above the whole
// page and hides the labels until it ends.
export function Highlight({ group, className = '' }: { group: string; className?: string }) {
  const ref = useRef<HTMLSpanElement>(null)

  useLayoutEffect(() => {
    const element = ref.current!
    const box = boxOf(element)
    const previous = claims.get(group)
    const claim: Claim = { box, owner: element }
    claims.set(group, claim)
    if (previous && previous.owner !== element && !reducedMotion()) slide(element, previous.box, box)
    // Crossing a breakpoint moves the items without rendering anything.
    const refresh = () => {
      if (claim.owner === element) claim.box = boxOf(element)
    }
    window.addEventListener('resize', refresh)
    return () => {
      window.removeEventListener('resize', refresh)
      claim.owner = null
      // A highlight of the group that mounts in the same render takes the box over before this runs; if none did,
      // the group has left the page, and one coming back later must not slide in from a stale place.
      queueMicrotask(() => {
        if (claims.get(group) === claim) claims.delete(group)
      })
    }
  }, [group])

  // Items also move when the page renders without the selection changing (a badge appears), so the box is kept current.
  useLayoutEffect(() => {
    const claim = claims.get(group)
    if (claim && claim.owner === ref.current) claim.box = boxOf(ref.current)
  })

  return <span ref={ref} aria-hidden className={`absolute inset-0 ${className}`} />
}
