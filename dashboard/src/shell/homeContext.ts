import { createContext, useContext } from 'react'
import type { Home } from '../useHome'

export const HomeContext = createContext<Home | undefined>(undefined)

// The home the shell loads once above every route, so moving between views keeps its event stream open.
export function useHomeData(): Home {
  const home = useContext(HomeContext)
  if (!home) throw new Error('useHomeData is only for views inside the shell.')
  return home
}
