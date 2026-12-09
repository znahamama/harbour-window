/** The header band and an empty page: what a direct visit shows for the moment a lazy route loads. */
export function PageShell() {
  return (
    <div className="flex min-h-svh flex-col" aria-busy="true">
      <div className="contours h-[7.5rem] bg-harbour" />
      <div className="flex-1" />
    </div>
  )
}
