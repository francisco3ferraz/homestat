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

**Period**:
One calendar month, **Season** or calendar year, starting and ending at midnight in the home's timezone. Only Periods of the same kind are compared with each other.
_Avoid_: Range (that is a stretch of time up to now), interval

**Season**:
Three whole calendar months: spring is March to May, summer June to August, autumn September to November, winter December to February. A winter is named by both years it spans (e.g. Winter 2026/27).

**Comparison**:
One **Metric** in one or more **Rooms** over two to five **Periods** of the same kind. A **Reading** counts for the Room its **Device** was in when the Reading was received, even if the Device has since moved or been forgotten. While one of the Periods is unfinished, the figures of all of them cover only as many days as it has completed.
_Avoid_: Trend, report

**Unassigned Device**:
A discovered **Device** not yet placed in a **Room**; visible, but its **Readings** never notify anyone.

## Firmware

**Firmware Release**:
One build of the **Device** firmware, uploaded by the Admin, with its version. One Release fits every Device; each Device reports which Release it is running.
_Avoid_: Image, build, binary (for the Release itself)

**Rollout**:
Taking one **Firmware Release**, newer or older, to the home's **Devices** over the air. It starts on a single **Test Device**. It **passes** when the Test Device reports the Release and stays online for 10 minutes; the Release then becomes the **Current Release**, and the other Devices are updated from there. It **fails** when the Test Device goes back to its previous Release, or hasn't passed 20 minutes after it was told to update; **Admins** are notified, and a Release whose Rollout failed is never rolled out again. One Rollout runs at a time.
_Avoid_: Flash, deployment, update (for the whole process)

**Test Device**:
The one **Device** the Admin picks to receive a **Rollout**'s **Firmware Release** first. Picked per Rollout.
_Avoid_: Canary, pilot

**Current Release**:
The **Firmware Release** whose **Rollout** passed most recently: the one every **Device** should be running.
_Avoid_: Latest release (it need not be the newest)

**Outdated Device**:
A **Device** that reports running a **Firmware Release** other than the **Current Release**; one that reports none is never Outdated. Only an online Outdated Device can be updated.

## Places & people

**Room**:
A named place in the home that holds zero or more **Devices**.
_Avoid_: Zone, area, location

**Placement**:
A stretch of time one **Device** spent in one **Room**: from being placed there until it was moved, made Unassigned or forgotten. A **Reading** counts for the Room of the Placement it was received in.
_Avoid_: Assignment, location history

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
