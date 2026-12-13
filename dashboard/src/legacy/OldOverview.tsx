import Persons from './Persons.tsx'
import Metrics from './Metrics.tsx'
import { useHomeData } from '../home/context'

// The sections of the single page from before the shell that no new view holds yet, shown under the Overview.
export default function OldOverview() {
  const home = useHomeData()
  const { rooms, metrics, persons } = home

  // Shows nothing while the home loads: the Overview above says it is loading.
  return (
    <div className="legacy">
      {rooms === undefined || metrics === undefined || persons === undefined ? null : (
        <>
          <Persons persons={persons} rooms={rooms} home={home} />
          <Metrics metrics={metrics} home={home} />
        </>
      )}
    </div>
  )
}
