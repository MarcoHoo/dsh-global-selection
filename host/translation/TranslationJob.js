// One timer and one cancellation signal per request. A provider may ignore
// AbortSignal during model discovery or while awaiting the next stream chunk.
export class TranslationJob {
  constructor(id, settings, timeoutMs) {
    this.id = id
    this.settings = settings
    this.started = performance.now()
    this.controller = new AbortController()
    this.signal = this.controller.signal
    this.state = 'preparing'
    this.deadline = setTimeout(() => this.abort('timeout'), timeoutMs)
    this.deadline.unref?.()
  }

  get elapsed() { return Math.round(performance.now() - this.started) }

  async run(task) {
    let cancel
    const aborted = new Promise((_, reject) => {
      cancel = () => reject(this.signal.reason)
      this.signal.addEventListener('abort', cancel, { once: true })
    })
    try {
      return await Promise.race([task(), aborted])
    } finally {
      this.signal.removeEventListener('abort', cancel)
      clearTimeout(this.deadline)
    }
  }

  abort(reason) {
    if (this.signal.aborted) return
    this.state = reason === 'timeout' ? 'timeout' : 'cancelled'
    clearTimeout(this.deadline)
    this.controller.abort(new Error(reason))
  }
}
