import PageHeading from '../../components/PageHeading'

export default function NotFound() {
  return (
    <>
      <PageHeading title="Not found" />
      <p className="text-sm text-muted">There’s no page at this address.</p>
    </>
  )
}
