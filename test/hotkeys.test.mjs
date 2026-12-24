import test from 'node:test'
import assert from 'node:assert/strict'
import { setImmediate } from 'node:timers/promises'
import { createHotkeyChannel } from '../host/routes/HotkeyRoute.js'
import { DEFAULTS } from '../logic.js'

const fields = ['hotkey', 'screenshotHotkey', 'pinHotkey', 'pinClickThroughHotkey', 'recordingHotkey']
function channel() {
  const sent = []
  const bridge = createHotkeyChannel(message => { sent.push(message); return true })
  const url = 'http://localhost' + bridge.route.path
  const get = () => bridge.route.fetch(new Request(url))
  const post = (body, signal) => bridge.route.fetch(new Request(url, {
    method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(body), signal,
  }))
  const items = fields.map(field => ({
    field, configured: DEFAULTS[field], active: DEFAULTS[field], status: DEFAULTS[field] ? 'registered' : 'unset',
    errorCode: 0, conflictWith: '',
  }))
  bridge.configure({ type: 'init', config: {} })
  const status = { type: 'hotkey-status', revision: sent.at(-1).revision, items }
  return { bridge, get, post, sent, status }
}

test('hotkey channel accepts only complete, current snapshots and exposes only shortcut fields', async () => {
  const { bridge, get, sent, status } = channel()
  assert.equal((await get()).status, 503)
  bridge.receive({ ...status, items: status.items.slice(1) })
  bridge.receive({ ...status, items: status.items.map(item => ({ ...item, field: 'hotkey' })) })
  bridge.receive({ ...status, items: status.items.map(item => ({ ...item, status: 'unexpected' })) })
  assert.equal((await get()).status, 503)
  bridge.receive({ ...status, extra: true, items: status.items.map(item => ({ ...item, extra: 1 })) })
  const response = await get()
  assert.equal(response.headers.get('cache-control'), 'no-store')
  assert.deepEqual(await response.json(), { revision: status.revision, items: status.items })
  bridge.configure({ type: 'config', config: {} })
  bridge.receive(status)
  assert.equal((await get()).status, 503)
  const next = sent.at(-1).revision
  assert.ok(next > status.revision)
  bridge.receive({ ...status, revision: next })
  bridge.receive(status)
  assert.equal((await (await get()).json()).revision, next)
  bridge.reset()
  assert.equal((await get()).status, 503)
})

test('retry targets the selected field or all failures, waits for the matching reply and handles helper exit', async () => {
  const { bridge, post, sent, status } = channel()
  bridge.receive(status)
  const first = post({ action: 'retry', field: 'hotkey' })
  await setImmediate()
  const one = sent.at(-1)
  assert.equal(one.type, 'hotkey-retry')
  assert.equal(one.field, 'hotkey')
  const second = post({ action: 'retry', field: '*' })
  await setImmediate()
  const all = sent.at(-1)
  assert.notEqual(all.requestId, one.requestId)
  assert.equal(all.field, '*')
  const occupied = { ...status.items[0], configured: 'Alt+F8', status: 'occupied', errorCode: 1409 }
  bridge.receive({ ...status, requestId: all.requestId, items: [occupied, ...status.items.slice(1)] })
  assert.deepEqual((await (await second).json()).items[0], occupied)
  bridge.receive({ ...status, requestId: one.requestId })
  assert.deepEqual((await (await first).json()).items[0], status.items[0])
  const inFlight = post({ action: 'retry', field: '*' })
  await setImmediate()
  bridge.reset()
  assert.equal((await inFlight).status, 503)
})

test('editing forwards only an active plugin shortcut to the current listener, with cancellation', async () => {
  const { bridge, post, sent, status } = channel()
  bridge.receive(status)
  const token = 'editor-000001'
  const listen = post({ action: 'listen', token })
  await setImmediate()
  assert.deepEqual(sent.at(-1), { type: 'hotkey-listen', token })
  const captured = { type: 'hotkey-captured', token, spec: 'Alt+W' }
  bridge.receive({ ...captured, spec: 'unrelated' })
  bridge.receive({ ...captured, token: 'other' })
  bridge.receive(captured)
  assert.deepEqual(await (await listen).json(), { spec: 'Alt+W' })
  const again = post({ action: 'listen', token })
  await setImmediate()
  await post({ action: 'end', token })
  assert.equal((await (await again).json()).spec, null)
  assert.deepEqual(sent.at(-1), { type: 'hotkey-end', token })
  const cancel = new AbortController()
  const pending = post({ action: 'listen', token }, cancel.signal)
  await setImmediate()
  cancel.abort()
  assert.equal((await (await pending).json()).spec, null)
  assert.deepEqual(sent.at(-1), { type: 'hotkey-end', token })
})

test('unknown operations, bogus fields and malformed editor tokens never reach the helper', async () => {
  const { post, sent } = channel()
  for (const input of [{ action: 'shutdown' }, { action: 'retry', field: 'model' },
    { action: 'listen', token: '' }, { action: 'end', token: 'tab\nabc123' }, null]) {
    assert.equal((await post(input)).status, 400)
  }
  assert.equal(sent.length, 1)
})
