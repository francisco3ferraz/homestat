import { Link } from 'react-router'
import OldOverview from '../OldOverview'
import { useHomeData } from '../shell/homeContext'
import PageHeading from '../shell/PageHeading'
import { settingsHome } from '../shell/settingsPages'
import AttentionList from './AttentionList'
import RoomCard from './RoomCard'

export default function Overview() {
  const { rooms, devices, error } = useHomeData()

  return (
    <>
      <PageHeading title="Overview" />
      {rooms === undefined || devices === undefined ? (
        !error && <p className="text-sm text-muted">Loading…</p>
      ) : (
        <>
          <AttentionList />
          {rooms.length === 0 ? (
            <p className="text-sm text-muted">
              No Rooms yet.{' '}
              <Link to={settingsHome} className="text-ink underline decoration-line underline-offset-4 hover:decoration-ink">
                Add one in Settings
              </Link>
              , then place Devices in it.
            </p>
          ) : (
            // Rooms keep the backend's alphabetical order, so a Room is always in the same place, whatever its state.
            <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
              {rooms.map((room) => (
                <RoomCard key={room.id} room={room} />
              ))}
            </div>
          )}
        </>
      )}
      <div className="mt-16">
        <OldOverview />
      </div>
    </>
  )
}
