/** An on/off switch whose knob slides across. */
export default function Switch({ checked, label, onChange }: { checked: boolean; label: string; onChange: (checked: boolean) => void }) {
  return (
    <button
      type="button"
      role="switch"
      aria-checked={checked}
      aria-label={label}
      onClick={() => onChange(!checked)}
      className={`relative h-5 w-9 shrink-0 rounded-full transition-colors duration-200 ease-out ${checked ? 'bg-accent' : 'bg-line'}`}
    >
      <span
        aria-hidden
        className={`absolute top-0.5 left-0.5 size-4 rounded-full shadow transition-transform duration-200 ease-out ${
          checked ? 'translate-x-4 bg-on-accent' : 'bg-card'
        }`}
      />
    </button>
  )
}
