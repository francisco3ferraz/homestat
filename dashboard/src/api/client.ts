import createClient from 'openapi-fetch'
import type { components, paths } from './schema'

export type Device = components['schemas']['Device']
export type Sensor = components['schemas']['Sensor']
export type SensorMetric = components['schemas']['SensorMetric']
export type Room = components['schemas']['Room']
export type Reading = components['schemas']['Reading']

export const api = createClient<paths>()
