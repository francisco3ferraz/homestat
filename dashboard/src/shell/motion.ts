// Animations started from script ignore the stylesheet's reduced-motion rule, so each asks for itself.
export function reducedMotion() {
  return matchMedia('(prefers-reduced-motion: reduce)').matches
}
