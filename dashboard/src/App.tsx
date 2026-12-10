import Rooms from './Rooms.tsx'
import UnassignedDevices from './UnassignedDevices.tsx'
import { useHome } from './useHome'

export default function App() {
  const home = useHome()
  const { devices, rooms, live, error } = home

  return (
    <>
      <header className="topbar">
        <span className="brand">Homestat</span>
        <span className={live ? 'badge online' : 'badge offline'}>{live ? 'Live' : 'Reconnecting…'}</span>
      </header>
      <main>
        {error && (
          <p role="alert" className="error">
            {error}
          </p>
        )}
        {devices === undefined || rooms === undefined ? (
          !error && <p>Loading…</p>
        ) : (
          <>
            <Rooms devices={devices} rooms={rooms} home={home} />
            <UnassignedDevices devices={devices.filter((d) => d.roomId === null)} rooms={rooms} home={home} />
          </>
        )}
      </main>
    </>
  )
}
