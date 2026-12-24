// v1 helpers consume snapshots, v2 helpers can append just the unsent suffix.
// The terminal result always carries the full, trimmed text for reconciliation.
export class StreamAccumulator {
  constructor(patches, deliver, signal) {
    this.patches = patches
    this.deliver = deliver
    this.signal = signal
    this.value = ''
    this.offset = 0
    this.sequence = 0
    this.lastSent = -Infinity
    this.timer = null
    this.hasDeltas = false
  }

  accept(chunk) {
    if (chunk.type === 'text-delta') {
      if (typeof chunk.text !== 'string' || !chunk.text) return
      this.hasDeltas = true
      this.value += chunk.text
    } else if (chunk.type === 'block-end' && chunk.block?.type === 'text') {
      // Some providers only produce the completed block, others echo deltas.
      const full = chunk.block.text
      if (!this.hasDeltas && typeof full === 'string') this.value += full
      this.hasDeltas = false
    } else return

    const remaining = 30 - (performance.now() - this.lastSent)
    if (remaining <= 0) this.flush()
    else if (!this.timer && this.offset < this.value.length) {
      this.timer = setTimeout(() => this.flush(), remaining)
      this.timer.unref?.()
    }
  }

  flush() {
    this.dispose()
    if (this.signal.aborted || this.offset === this.value.length) return
    // Never split an emoji between independently deserialized JSON lines.
    const last = this.value.charCodeAt(this.value.length - 1)
    if (last >= 0xd800 && last <= 0xdbff) return
    const text = this.patches ? this.value.slice(this.offset) : this.value
    this.offset = this.value.length
    this.lastSent = performance.now()
    this.sequence++
    this.deliver(this.patches ? { text, seq: this.sequence, append: true } : { text })
  }

  finish(reason) {
    if (reason?.kind === 'error' || reason?.kind === 'aborted') {
      const { code, message } = reason.failure || {}
      throw new Error([code, message ?? 'translation failed'].filter(Boolean).join(': '))
    }
    const text = this.value.trim()
    if (!text) {
      throw new Error(reason?.kind === 'max-tokens'
        ? 'the model ran out of output tokens before returning a translation'
        : 'the model returned no translation')
    }
    this.flush()
    return this.patches ? { text, seq: this.sequence + 1 } : { text }
  }

  dispose() {
    if (this.timer !== null) clearTimeout(this.timer)
    this.timer = null
  }
}
