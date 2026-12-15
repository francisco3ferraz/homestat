import createClient from 'openapi-fetch'
import type { components, paths } from './schema'

export type Device = components['schemas']['Device']
export type Sensor = components['schemas']['Sensor']
export type SensorMetric = components['schemas']['SensorMetric']
export type Room = components['schemas']['Room']
export type Reading = components['schemas']['Reading']
export type ReadingHistory = components['schemas']['ReadingHistory']
export type Metric = components['schemas']['Metric']
export type MetricConflict = components['schemas']['MetricConflict']
export type MetricConflictResolution = components['schemas']['MetricConflictResolution']
export type MetricKind = components['schemas']['MetricKind']
export type AlertRule = components['schemas']['AlertRule']
export type AlertRuleRequest = components['schemas']['AlertRuleRequest']
export type RuleCondition = components['schemas']['RuleCondition']
export type ConditionOperator = components['schemas']['ConditionOperator']
export type Alert = components['schemas']['Alert']
export type AlertStatus = components['schemas']['AlertStatus']
export type Person = components['schemas']['Person']
export type PersonRequest = components['schemas']['PersonRequest']
export type Notification = components['schemas']['Notification']
export type NotificationStatus = components['schemas']['NotificationStatus']
export type NotificationSubject = components['schemas']['NotificationSubject']
export type SystemStatus = components['schemas']['SystemStatus']
export type FirmwareRelease = components['schemas']['FirmwareRelease']
export type FirmwareReleaseState = components['schemas']['FirmwareReleaseState']

export const api = createClient<paths>()
