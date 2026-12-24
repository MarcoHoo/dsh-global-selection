import test from 'node:test'
import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import { CAPABILITIES, PROTOCOL } from '../config/protocol.js'
import { startFixture, settle } from './helper-fixture.mjs'

const { version } = JSON.parse(readFileSync(new URL('../package.json', import.meta.url)))
const modern = { version, protocol: PROTOCOL, capabilities: CAPABILITIES }
const request = (id = 'r1', text = 'test') => ({ type: 'translate', id, text })
const local = stream => ({ async prepareCall(config) { return { config, stream } } })
const delta = text => ({ type: 'text-delta', text })

test('v2 sends ordered suffixes, coalesces bursts, ignores reasoning and finishes with one full result', async t => {
  const bridge = await startFixture(t, { llm: local(async function* () {
    yield { type: 'reasoning-delta', text: 'private text' }
    yield { type: 'block-end', block: { type: 'reasoning', text: 'private text' } }
    yield delta('first')
    yield delta(' ')
    yield delta('中')
    bridge.advance(32)
    yield delta('文')
    yield delta('\ud83d')
    bridge.advance(30)
    yield delta('\ude03')
    yield { type: 'block-end', block: { type: 'text', text: 'first 中文😃' } }
    yield { type: 'block-end', block: { type: 'text', text: '!' } }
  }) })
  assert.equal(bridge.commands[0].protocol, PROTOCOL)
  bridge.ready(modern)
  bridge.current.send(request())
  await settle()
  const frames = bridge.commands.filter(c => c.type === 'translation-delta')
  assert.deepEqual(frames.map(m => [m.id, m.seq, m.append, m.text]), [
    ['r1', 1, true, 'first'], ['r1', 2, true, ' 中文'], ['r1', 3, true, '😃'], ['r1', 4, true, '!'],
  ])
  const done = bridge.commands.at(-1)
  assert.equal(done.text, 'first 中文😃!')
  assert.equal(done.seq, 5)
  assert.equal(done.type, 'translation-done')
  assert.doesNotMatch(JSON.stringify(bridge.commands), /private text/)
  assert.equal(bridge.timers.size, 0)
})

for (const peer of [{}, { protocol: 1 }, { ...modern, capabilities: ['hotkeys', 'selection-policy'] }]) {
  test('older helper uses full snapshots and advertises an update, protocol=' + peer.protocol, async t => {
    const bridge = await startFixture(t, { llm: local(async function* () {
      yield delta('a')
      bridge.advance(35)
      yield delta('b')
    }) })
    bridge.ready(peer)
    const { revision } = bridge.commands.at(-2)
    const items = ['hotkey', 'screenshotHotkey', 'pinHotkey', 'pinClickThroughHotkey', 'recordingHotkey']
      .map(field => ({ field, active: '', configured: '', status: 'unset' }))
    bridge.current.send({ type: 'hotkey-status', revision, items })
    const info = await (await bridge.status()).json()
    assert.equal(info.bridge.update, true)
    if (peer.protocol === PROTOCOL) {
      assert.equal(info.bridge.programs, false)
      assert.equal((await bridge.rules({ action: 'listPrograms' })).status, 503)
    }
    bridge.current.send(request())
    await settle()
    const updates = bridge.commands.filter(c => c.type === 'translation-delta')
    assert.deepEqual(updates.map(m => m.text), ['a', 'ab'])
    assert.ok(updates.every(m => !('append' in m) && !('seq' in m)))
  })
}

test('protocol mismatch stops the helper once and closes both routes without a restart loop', async t => {
  const bridge = await startFixture(t)
  bridge.ready({ ...modern, protocol: 9999 })
  assert.equal(bridge.commands.at(-1).type, 'shutdown')
  bridge.current.exit()
  for (const response of [await bridge.status(), await bridge.rules()]) {
    assert.equal(response.status, 503)
    assert.equal((await response.json()).error, 'helper-incompatible')
  }
  while (bridge.fireNext() !== null) assert.equal(bridge.children.length, 1)
  assert.equal(bridge.errors.length, 1)
})

test('a stalled provider times out even if it never resolves its promise', async t => {
  const bridge = await startFixture(t, { llm: { prepareCall() { return new Promise(() => {}) } } })
  bridge.ready(modern)
  bridge.current.send(request())
  await settle()
  assert.equal(bridge.fireNext(), 90000)
  await settle()
  assert.equal(bridge.commands.at(-1).errorKey, 'timeout')
  assert.equal(bridge.timers.size, 0)
})

test('replacing and cancelling a stream discard buffered text, late errors and all delayed flushes', async t => {
  const resumes = []
  const bridge = await startFixture(t, { llm: local(async function* () {
    yield delta('first')
    yield delta('buffered')
    await new Promise(resolve => resumes.push(resolve))
    throw new Error('late')
  }) })
  bridge.ready(modern)
  bridge.current.send(request())
  await settle()
  bridge.current.send(request())
  await settle()
  bridge.current.send({ type: 'cancel', id: 'r1' })
  const length = bridge.commands.length
  for (const resume of resumes) resume()
  await settle()
  assert.equal(bridge.commands.length, length)
  assert.equal(bridge.timers.size, 0)
  assert.equal(bridge.commands.filter(m => m.type === 'translation-delta').length, 2)
})

test('blocked, blank, oversized and failed requests emit no successful completion', async t => {
  const bridge = await startFixture(t, { llm: local(async function* () {
    yield delta('partial')
    yield { type: 'finish', reason: { kind: 'error', failure: { message: 'HTTP 429' } } }
  }) })
  bridge.ready(modern)
  for (const [text, key] of [[' ', 'noText'], ['x'.repeat(8001), 'tooLong'], ['test', 'rateLimit']]) {
    bridge.current.send(request('r', text))
    await settle()
    assert.equal(bridge.commands.at(-1).errorKey, key)
  }
  assert.equal(bridge.commands.filter(m => m.type === 'translation-done').length, 0)
})
