import { Link } from 'react-router'
import PageHeading from '../../components/PageHeading'

// A view with nothing of its own yet: it sends the Admin to the Overview, which shows everything.
export default function Placeholder({ title }: { title: string }) {
  return (
    <>
      <PageHeading title={title} />
      <p className="text-sm text-muted">
        This view isn’t built yet. Everything it will show is on the{' '}
        <Link to="/" className="text-ink underline decoration-line underline-offset-4 hover:decoration-ink">
          Overview
        </Link>{' '}
        for now.
      </p>
    </>
  )
}
