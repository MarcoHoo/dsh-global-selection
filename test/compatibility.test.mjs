import test from 'node:test'
import assert from 'node:assert/strict'
import { setImmediate } from 'node:timers/promises'
import { createPolicyChannel } from '../host/routes/CompatibilityRoute.js'

const revision = '0'.repeat(32)
const catalog = [
  { key: ':wps', label: 'WPS Office', locked: false, members: ['wps', 'et', 'wpp'] },
]
const state = { catalog, mode: 'safe', revision, protect: true, storageError: false, rules: { example: 'off' }, paused: ['fixture'] }
function setup() {
  const sent = []
  const bridge = createPolicyChannel(message => { sent.push(message); return true })
  const url = 'http://localhost' + bridge.route.path
  const get = () => bridge.route.fetch(new Request(url))
  const post = (body, signal) => bridge.route.fetch(new Request(url, {
    method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ revision, ...body }), signal,
  }))
  return { sent, bridge, get, post }
}

test('selection rules route correlates replies and returns only compatibility settings', async () => {
  const { sent, bridge, get, post } = setup()
  const read = get()
  const edit = post({ action: 'set', app: 'My App.exe', value: 'manual', text: 'secret', type: 'shutdown' })
  await setImmediate()
  assert.deepEqual(sent.map(m => m.action), ['read', 'set'])
  assert.deepEqual(sent[1], { type: 'selection-policy', requestId: sent[1].requestId, revision,
    action: 'set', app: 'My App.exe', value: 'manual' })
  bridge.receive({ requestId: sent[1].requestId, error: 'changed', state })
  assert.equal((await edit).status, 409)
  bridge.receive({ requestId: sent[0].requestId, state: { ...state, rules: { foo: 'invalid' } } })
  bridge.receive({ requestId: sent[0].requestId, state: { ...state, text: 'not exposed' } })
  const response = await read
  assert.equal(response.headers.get('cache-control'), 'no-store')
  assert.deepEqual(await response.json(), { state, error: null })
})

test('program picker is on demand, independent of polling, and returns names only', async () => {
  const { sent, bridge, get, post } = setup()
  const read = get()
  const list = post({ action: 'listPrograms', revision: undefined, app: 'ignored', value: 'off' })
  await setImmediate()
  assert.deepEqual(sent[1], { type: 'selection-policy', action: 'listPrograms', requestId: sent[1].requestId })
  const programs = ['Outlook.exe', 'My App.exe', '程序.EXE']
  bridge.receive({ requestId: sent[1].requestId, programs, state, titles: ['private'] })
  bridge.receive({ requestId: sent[0].requestId, programs, state })
  const result = await list
  assert.equal(result.headers.get('cache-control'), 'no-store')
  assert.deepEqual(await result.json(), { programs })
  assert.deepEqual(await (await read).json(), { state, error: null })
  for (const invalid of [undefined, null, [123], ['../app.exe'], ['C:\\App.exe'], ['no-extension'], ['.exe'], [':wps.exe']]) {
    const query = post({ action: 'listPrograms' })
    await setImmediate()
    bridge.receive({ requestId: sent.at(-1).requestId, state, programs: invalid })
    assert.equal((await query).status, 503)
  }
  const controller = new AbortController()
  const cancelled = post({ action: 'listPrograms' }, controller.signal)
  await setImmediate()
  controller.abort()
  assert.equal((await cancelled).status, 503)
  bridge.receive({ requestId: sent.at(-1).requestId, programs })
  const empty = post({ action: 'listPrograms' })
  await setImmediate()
  bridge.receive({ requestId: sent.at(-1).requestId, programs: [] })
  assert.deepEqual(await (await empty).json(), { programs: [] })
})

test('selection rules route rejects paths, arbitrary commands and malformed edits, and cancels pending reads', async () => {
  const { sent, bridge, post, get } = setup()
  for (const fields of [
    { action: 'set', app: ':reserved', value: 'auto' }, { action: 'resume', app: ':wps' },
    { action: 'remove', app: ':bogus' }, { action: 'set', app: ':wps.exe', value: 'off' },
    { action: 'shutdown' }, { action: 'read' }, { action: 'mode', value: 'unsafe' },
    { action: 'set', app: 'test.exe', value: 'bad' }, { action: 'set', app: 'x'.repeat(245), value: 'off' },
    { action: 'reset', revision: '' }, { action: 'resume', app: '../abc' }, { action: 'protect', value: {} },
  ]) assert.equal((await post(fields)).status, 400)
  assert.equal(sent.length, 0)
  const abort = new AbortController()
  const save = post({ action: 'protect', value: 'false' }, abort.signal)
  const read = get()
  await setImmediate()
  abort.abort()
  assert.equal((await save).status, 503)
  bridge.reset()
  assert.equal((await read).status, 503)
})

test('group rule writes stay scoped and only expose application metadata from the native catalog', async () => {
  const { sent, bridge, post, get } = setup()
  const result = post({ action: 'set', app: ':wps', value: 'off', members: ['any'], catalog: [] })
  await setImmediate()
  const message = sent[0]
  assert.deepEqual(message, { type: 'selection-policy', requestId: message.requestId, revision,
    action: 'set', app: ':wps', value: 'off' })
  const updated = { ...state, rules: { ':wps': 'off', et: 'manual' } }
  bridge.receive({ requestId: message.requestId, state: { ...updated, catalog: catalog.map(g => ({ ...g, extra: 'hidden' })) } })
  assert.deepEqual((await (await result).json()).state, updated)
  const invalid = get()
  await setImmediate()
  bridge.receive({ requestId: sent[1].requestId, state: { ...state, catalog: [catalog[0], { ...catalog[0], key: ':other', locked: false }] } })
  assert.equal((await invalid).status, 503)
})
