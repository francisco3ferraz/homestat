# Homestat

A home monitoring platform: **Devices** around the house report **Readings**, and the right people get notified when something in their rooms needs attention.

## Hardware & data

**Device**:
One physical board (an ESP32) that announces itself and reports **Readings**. It is the unit that is discovered and placed in a **Room**.
_Avoid_: Board, node, sensor (for the whole board)

**Sensor**:
One physical component attached to a **Device** (e.g. a DHT11, a PIR) that measures one or more **Metrics**.
_Avoid_: Probe, module

**Metric**:
A named quantity with one unit and kind, shared across the whole home (e.g. temperature in °C, motion as yes/no). Many **Sensors** on many **Devices** can report the same Metric.
_Avoid_: Measurement, channel, field

**Metric Conflict**:
When a **Device** announces a known **Metric** with a different unit or kind than the one already defined; its **Readings** for that Metric are held until the conflict is resolved. The Admin resolves it by adopting the Device's unit for the Metric, or by keeping the Metric's and accepting the Device's unit as meaning the same (e.g. "C" for "°C"). A Metric never changes kind, so a conflict over kind clears only when the Device announces the Metric's kind again.

**Reading**:
One timestamped value of a **Metric**.
_Avoid_: Sample, datapoint, event

**Hourly Summary**:
The min, avg and max of one **Metric** on one **Device** over one hour by the backend's clock, kept after its raw **Readings** are dropped at 30 days. For a yes/no Metric, avg is the share of Readings that were yes.
_Avoid_: Rollup, bucket, aggregate

**Unassigned Device**:
A discovered **Device** not yet placed in a **Room**; visible, but its **Readings** never notify anyone.

## Places & people

**Room**:
A named place in the home that holds zero or more **Devices**.
_Avoid_: Zone, area, location

**Person**:
Someone with a phone number who may be notified; not a dashboard user.
_Avoid_: User, contact, member

**Subscription**:
The link saying a **Person** is notified about a **Room**. A Person may have none, one or many; a Room may have many.
_Avoid_: Assignment, membership

**Admin**:
A **Person** who also receives system notifications (e.g. a **Device** going offline), regardless of their **Subscriptions**.
_Avoid_: Owner, operator

**Admin Login**:
The single dashboard login, username "admin" and a password set in configuration. It belongs to no **Person**, **Admin** or not.

## Alerting

**Alert Rule**:
A condition on a **Metric**, either a **Room Rule** or a **Device Rule**.
_Avoid_: Trigger, automation, threshold (for the rule itself: a threshold is the value its condition compares against)

**Room Rule**:
An **Alert Rule** covering every **Device** in a chosen set of **Rooms** (or all Rooms).

**Device Rule**:
An **Alert Rule** pinned to one **Device**; for that Device it replaces any **Room Rule** on the same **Metric**.

**Alert**:
One occurrence of an **Alert Rule**'s condition holding (for its required duration). It is **Firing** until the condition stops holding, then **Resolved**; subscribers hear about both. While the condition holds but not yet for long enough, the Alert is **Pending**; if it stops holding first, the Alert is **Cancelled** and nobody hears about it.
_Avoid_: Alarm, incident, event

**Notification**:
One WhatsApp to one **Person** about an **Alert** firing, resolving or still Firing at its rule's reminder interval (or, for **Admins**, a system event), with its delivery status. A test Notification, sent from the dashboard, checks a Person can be reached. Recipients of an Alert are fixed when it fires.
_Avoid_: Message, alert (for the message itself)

**Offline Device**:
A **Device** that has stopped reporting; after a grace period only **Admins** are notified.
