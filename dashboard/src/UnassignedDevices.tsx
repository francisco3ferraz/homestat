import type { Device, Room } from './api/client'
import DeviceCard from './DeviceCard'
import type { Home } from './useHome'

type Props = {
  devices: Device[]
  rooms: Room[]
  home: Home
}

export default function UnassignedDevices({ devices, rooms, home }: Props) {
  return (
    <section aria-labelledby="unassigned-heading">
      <h1 id="unassigned-heading">Unassigned Devices</h1>
      <p className="hint">Devices that have announced themselves but aren't placed in a Room yet.</p>
      {devices.length === 0 ? (
        <p>No Unassigned Devices. Power a new one on and it will show up here.</p>
      ) : (
        <ul className="devices">
          {devices.map((device) => (
            <DeviceCard key={device.id} device={device} rooms={rooms} home={home} />
          ))}
        </ul>
      )}
    </section>
  )
}
