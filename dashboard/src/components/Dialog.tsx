import { useId, useLayoutEffect, useRef, type ReactNode } from 'react'

/**
 * A modal dialog over the page, open for as long as it is rendered. Escape, a click on the backdrop or the caller's
 * own Cancel all close it through onClose, which must stop rendering it. Its backdrop fades and it scales in.
 */
export default function Dialog({ title, onClose, children }: { title: string; onClose: () => void; children: ReactNode }) {
  const ref = useRef<HTMLDialogElement>(null)
  const headingId = useId()
  // A press that starts inside and is released on the backdrop (selecting text, say) is not a click outside.
  const pressedOutside = useRef(false)

  useLayoutEffect(() => {
    if (!ref.current?.open) ref.current?.showModal()
  }, [])

  return (
    // The dialog itself is only hit on its backdrop: its content fills the box.
    <dialog
      ref={ref}
      aria-labelledby={headingId}
      onClose={onClose}
      onPointerDown={(e) => (pressedOutside.current = e.target === e.currentTarget)}
      onClick={(e) => pressedOutside.current && e.target === e.currentTarget && onClose()}
      className="m-auto w-[min(42rem,calc(100%-2rem))] animate-pop-in rounded-2xl border border-line bg-card p-0 text-ink shadow-2xl backdrop:animate-fade-in backdrop:bg-black/40 backdrop:backdrop-blur-[2px]"
    >
      <div className="p-5">
        <h2 id={headingId} className="mb-4 text-lg font-semibold">
          {title}
        </h2>
        {children}
      </div>
    </dialog>
  )
}
