import UnassignedDevices from './UnassignedDevices.tsx'

export default function App() {
  return (
    <>
      <header className="topbar">
        <span className="brand">Homestat</span>
      </header>
      <main>
        <UnassignedDevices />
      </main>
    </>
  )
}
