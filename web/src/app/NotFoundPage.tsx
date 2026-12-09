import { Link } from 'react-router'

export function NotFoundPage() {
  return (
    <div className="py-16">
      <h2 className="font-condensed text-2xl font-semibold">Nothing charted here</h2>
      <p className="mt-2 text-ink-soft">
        That page doesn&apos;t exist.{' '}
        <Link to="/" className="font-medium text-sounding underline underline-offset-2">
          Back to conditions now
        </Link>
      </p>
    </div>
  )
}
