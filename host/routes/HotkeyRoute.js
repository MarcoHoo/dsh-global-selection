// Owner-only DSH Connection route. The browser can query registrations, retry
// configured shortcuts and edit our existing chords. It cannot send arbitrary
// helper commands or read other helper traffic.
import { randomUUID } from 'node:crypto'
import { HOTKEY_FIELDS } from '../../config/settings.js'

const fields = new Set(HOTKEY_FIELDS)
const states = new Set(['registered', 'disabled', 'unset', 'paused', 'duplicate', 'occupied', 'invalid', 'failed'])
const reply = (value, status = 200) => Response.json(value, { status, headers: { 'cache-control': 'no-store' } })

export function createHotkeyChannel(send, restartExhausted = () => false) {
  let revision = 0
  let snapshot = null
  let listener = null
  let lastRead = 0
  const pending = new Map()

  function wait(id, timeout, signal) {
    return new Promise(resolve => {
      const timer = setTimeout(finish, timeout)
      function finish(result = null) {
        clearTimeout(timer)
        pending.delete(id)
        signal.removeEventListener('abort', cancel)
        resolve(result)
      }
      const cancel = () => finish()
      pending.set(id, finish)
      signal.addEventListener('abort', cancel, { once: true })
      if (signal.aborted) cancel()
    })
  }

  function endCapture() {
    if (listener === null) return
    pending.get(listener)?.()
    send({ type: 'hotkey-end', token: listener })
    listener = null
  }

  async function handle(request) {
    if (request.method === 'GET') {
      lastRead = Date.now()
      if (restartExhausted()) return reply({ error: 'helper-stopped' }, 503)
      return reply(snapshot, snapshot ? 200 : 503)
    }
    if (request.method !== 'POST' || !request.headers.get('content-type')?.startsWith('application/json')) return reply(null, 400)
    const body = await request.json().catch(() => null)
    if (body?.action === 'retry' && (body.field === '*' || fields.has(body.field))) {
      if (pending.size >= 8) return reply(null, 429)
      const requestId = randomUUID()
      if (!send({ type: 'hotkey-retry', requestId, field: body.field })) return reply(null, 503)
      const result = await wait(requestId, 3000, request.signal)
      return reply(result, result ? 200 : 503)
    }
    // Short long-poll for shortcuts already registered by this plugin. No
    // keyboard hook, no persistent key history, and no background listener.
    if (typeof body?.token !== 'string' || !/^[a-zA-Z0-9-]{8,64}$/.test(body.token)) return reply(null, 400)
    const token = body.token
    if (body.action === 'end') {
      if (token === listener) endCapture()
      return reply(null)
    }
    if (body.action !== 'listen') return reply(null, 400)
    if (listener !== token) endCapture()
    if (pending.has(token)) return reply(null, 409)
    if (!send({ type: 'hotkey-listen', token })) return reply(null, 503)
    listener = token
    const spec = await wait(token, 2400, request.signal)
    if (request.signal.aborted && listener === token) endCapture()
    return reply({ spec })
  }

  return {
    route: { path: '/api/dsh-screenkit.hotkeys', methods: ['GET', 'POST'], requestBody: 'buffered', fetch: handle },
    configure(message) {
      // The visible settings page refreshes every 3.5 s. It already gives
      // immediate inline feedback. Always allow the startup summary.
      const quiet = message.type === 'config' && Date.now() - lastRead < 5000
      snapshot = null
      send({ ...message, revision: ++revision, quiet })
    },
    receive(message) {
      if (message.type === 'hotkey-captured') {
        if (listener !== null && message.token === listener && snapshot?.items.some(item => item.active && item.active === message.spec)) {
          pending.get(listener)?.(message.spec)
        }
        return
      }
      if (message.revision !== revision || !Array.isArray(message.items) || message.items.length !== fields.size) return
      const items = []
      for (const entry of message.items) {
        if (!fields.has(entry?.field) || items.some(item => item.field === entry.field) || !states.has(entry.status)
          || typeof entry.configured !== 'string' || typeof entry.active !== 'string') return
        const { field, configured, active, status, errorCode, conflictWith } = entry
        items.push({ field, configured, active, status, errorCode: Number.isInteger(errorCode) ? errorCode : 0,
          conflictWith: fields.has(conflictWith) ? conflictWith : '' })
      }
      snapshot = { revision, items }
      if (message.requestId) pending.get(message.requestId)?.(snapshot)
    },
    reset() {
      snapshot = null
      lastRead = 0
      revision++
      listener = null
      for (const finish of pending.values()) finish()
    },
  }
}
