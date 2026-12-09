/**
 * A small compass card with an arrow showing which way the wind is blowing toward. The source reports the
 * direction it blows from, so the arrow points the opposite way. Decorative: the text beside it says the same.
 */
export function WindDial({ fromDegrees }: { fromDegrees: number | null }) {
  const ticks = Array.from({ length: 16 }, (_, i) => i * 22.5)
  return (
    <svg viewBox="-32 -32 64 64" className="size-16 shrink-0 text-ink" aria-hidden="true">
      <circle r="29" className="fill-shoal/70 stroke-rule" strokeWidth="1" />
      {ticks.map((angle) => (
        <line
          key={angle}
          y1={-29}
          y2={angle % 90 === 0 ? -24 : -26.5}
          transform={`rotate(${angle})`}
          className="stroke-ink-faint"
          strokeWidth={angle % 90 === 0 ? 1.2 : 0.7}
        />
      ))}
      <text y="-15.5" textAnchor="middle" className="fill-ink-soft font-condensed" fontSize="7.5" fontWeight="600">
        N
      </text>
      {fromDegrees !== null ? (
        <g transform={`rotate(${(fromDegrees + 180) % 360})`}>
          <line y1="15" y2="-12" className="stroke-sounding" strokeWidth="2.6" strokeLinecap="round" />
          <path d="M0 -20 L6 -9 L0 -11.5 L-6 -9 Z" className="fill-sounding" />
          <circle cy="15" r="2.6" className="fill-chart stroke-sounding" strokeWidth="1.6" />
        </g>
      ) : (
        <circle r="2.5" className="fill-ink-faint" />
      )}
    </svg>
  )
}
