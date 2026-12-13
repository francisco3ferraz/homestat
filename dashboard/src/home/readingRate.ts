const windowMs = 60_000

/** Counts Readings as they arrive on the event stream, to tell how many arrived over the last minute. */
export class ReadingRate {
  private since = Date.now()
  private arrivals: { at: number; count: number }[] = []

  /** Starts counting afresh, for a stream that has just opened. */
  restart() {
    this.since = Date.now()
    this.arrivals = []
  }

  record(count: number) {
    const now = Date.now()
    this.arrivals = [...this.arrivals.filter((a) => now - a.at < windowMs), { at: now, count }]
  }

  /** The Readings that arrived in the minute before now, or undefined until counting has gone on for a minute. */
  perMinute(now: number) {
    if (now - this.since < windowMs) return undefined
    return this.arrivals.filter((a) => now - a.at < windowMs).reduce((sum, a) => sum + a.count, 0)
  }
}
