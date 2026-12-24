// One restart budget per activation. Measure stability from the first ready
// signal using a monotonic clock, so slow starts and clock changes don't count.
const STABLE_MS = 60_000
const DELAYS = [400, 800, 1600, 3200, 5000, 5000]

export function createHelperSupervisor(restart, log) {
  let readyAt = null
  let attempts = 0
  let timer = null
  let stopped = false
  let exhausted = false

  return {
    get exhausted() { return exhausted },
    ready() {
      if (!stopped && readyAt === null) readyAt = performance.now()
    },
    exited(detail) {
      if (stopped || timer !== null) return
      if (readyAt !== null && performance.now() - readyAt >= STABLE_MS) attempts = 0
      readyAt = null
      if (attempts >= DELAYS.length) {
        exhausted = true
        stopped = true
        log.error(`native helper exited repeatedly (${detail}); reload the plugin to retry`)
        return
      }
      const delay = DELAYS[attempts++]
      log.warn(`native helper is not running (${detail}); restarting in ${delay}ms (${attempts}/${DELAYS.length})`)
      timer = setTimeout(() => {
        timer = null
        if (!stopped) restart()
      }, delay)
      timer.unref?.()
    },
    stop() {
      stopped = true
      if (timer !== null) clearTimeout(timer)
      timer = null
    },
  }
}
