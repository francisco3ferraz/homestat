import { useLayoutEffect, useRef, type RefObject } from 'react'
import { useLocation, useNavigationType } from 'react-router'

export const ease = 'cubic-bezier(0.2, 0.8, 0.2, 1)'

// Animations started from script ignore the stylesheet's reduced-motion rule, so each asks for itself.
export function reducedMotion() {
  return matchMedia('(prefers-reduced-motion: reduce)').matches
}

// A new page fades in with a few pixels of rise. Only a new path is a new page: a tab, filter or range lives in the
// query string and keeps the page in place. A page opened from a link starts at the top; Back and Forward leave the
// scroll to the browser, which puts it back where it was.
export function useLiftIn(ref: RefObject<HTMLElement | null>) {
  const { pathname } = useLocation()
  // Read through a ref: as a dependency, a query change after Back would lift the page in again.
  const navigationType = useNavigationType()
  const navigation = useRef(navigationType)
  useLayoutEffect(() => {
    navigation.current = navigationType
  })
  useLayoutEffect(() => {
    if (navigation.current !== 'POP') window.scrollTo(0, 0)
    if (reducedMotion()) return
    ref.current?.animate(
      [
        { opacity: 0, transform: 'translateY(8px)' },
        { opacity: 1, transform: 'none' },
      ],
      { duration: 340, easing: ease },
    )
  }, [ref, pathname])
}
