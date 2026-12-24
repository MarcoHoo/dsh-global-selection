import test from 'node:test'
import assert from 'node:assert/strict'
import { startFixture, settle } from './helper-fixture.mjs'

for (const ready of [true, false]) {
  test('bounded restart after repeated exits ' + (ready ? 'following ready' : 'before ready'), async t => {
    const bridge = await startFixture(t)
    const delays = []
    for (let i = 0; i < 10; i++) {
      const child = bridge.current
      if (ready) bridge.ready()
      child.exit(i % 2)
      child.emit('exit', 1)
      if (i < 6) assert.equal(await (await bridge.status()).json(), null, 'ordinary restart is transient')
      const delay = bridge.fireNext()
      if (delay === null) break
      delays.push(delay)
    }
    assert.deepEqual(delays, [400, 800, 1600, 3200, 5000, 5000])
    assert.equal(bridge.children.length, 7)
    const response = await bridge.status()
    assert.equal(response.status, 503)
    assert.deepEqual(await response.json(), { error: 'helper-stopped' })
    assert.equal(bridge.errors.filter(line => line.includes('exited repeatedly')).length, 1)
  })
}

test('only 60 stable seconds after the first ready restore the restart budget', async t => {
  const bridge = await startFixture(t, { spawnFailure: n => n === 1 })
  assert.equal(bridge.fireNext(), 400)
  bridge.advance(65000)
  bridge.current.exit(0)
  assert.equal(bridge.fireNext(), 800)
  bridge.ready()
  bridge.advance(59999)
  bridge.current.exit()
  assert.equal(bridge.fireNext(), 1600)
  bridge.ready()
  bridge.advance(40000)
  bridge.ready()
  bridge.advance(20000)
  bridge.current.exit()
  assert.equal(bridge.fireNext(), 400)
  bridge.current.exit()
  bridge.stop()
  assert.equal(bridge.fireNext(), null)
})

test('settings change during translation applies to the next request only', async t => {
  const calls = []
  const bridge = await startFixture(t, { llm: {
    async prepareCall(route) {
      return { config: route, async *stream(options) { calls.push(options); yield { type: 'text-delta', text: 'ok' } } }
    },
  } })
  bridge.ready()
  bridge.current.send({ type: 'translate', id: 'one', text: 'fixture' })
  bridge.change({ model: 'modelB', translatePrompt: 'promptB {target}', reasoningEffort: 'high', targetLanguage: 'ja' })
  bridge.current.send({ type: 'translate', id: 'two', text: 'fixture' })
  await settle()
  assert.deepEqual(calls.map(c => [c.model, c.reasoningEffort]), [['modelA', 'low'], ['modelB', 'high']])
  assert.match(calls[0].system, /promptA/)
  assert.match(calls[1].system, /promptB/)
  assert.deepEqual(bridge.commands.filter(m => m.type === 'translation-done').map(m => m.id), ['one', 'two'])
})

test('late model preparation cannot stream or send a status after cancellation, replacement or helper exit', async t => {
  let streams = 0
  const pending = []
  const bridge = await startFixture(t, { llm: {
    prepareCall(route) {
      return new Promise(resolve => pending.push(() => resolve({
        config: route, async *stream() { streams++; yield { type: 'text-delta', text: 'ok' } },
      })))
    },
  } })
  bridge.ready()
  const message = { type: 'translate', id: 'same', text: 'fixture' }
  for (const operation of ['replace', 'cancel', 'exit']) {
    bridge.current.send(message)
    await settle()
    if (operation === 'replace') bridge.current.send(message)
    if (operation === 'cancel') bridge.current.send({ type: 'cancel', id: message.id })
    if (operation === 'exit') {
      bridge.current.exit()
      assert.equal(bridge.fireNext(), 400)
      bridge.ready()
    }
    const before = bridge.commands.length
    pending.shift()()
    await settle()
    assert.equal(bridge.commands.length, before, operation)
    assert.equal(streams, 0)
    if (operation === 'replace') bridge.current.send({ type: 'cancel', id: message.id })
    while (pending.length) pending.shift()()
    await settle()
    assert.equal(bridge.timers.size, 0)
  }
})

test('a model that ignores cancellation cannot update a dismissed translation or the next helper', async t => {
  let resume
  const bridge = await startFixture(t, { llm: {
    async prepareCall(route) {
      return { config: route, async *stream() {
        yield { type: 'text-delta', text: 'first' }
        await new Promise(resolve => { resume = resolve })
        yield { type: 'text-delta', text: 'late' }
      } }
    },
  } })
  bridge.ready()
  for (const action of ['cancel', 'exit', 'timeout']) {
    bridge.current.send({ type: 'translate', id: 'closed', text: 'fixture' })
    await settle()
    assert.equal(bridge.commands.at(-1).type, 'translation-delta')
    if (action === 'cancel') bridge.current.send({ type: 'cancel', id: 'closed' })
    if (action === 'exit') {
      bridge.current.exit()
      assert.equal(bridge.fireNext(), 400)
      bridge.ready()
    }
    if (action === 'timeout') assert.equal(bridge.fireNext(), 90000)
    assert.equal(bridge.timers.size, 0)
    const before = bridge.commands.length
    resume()
    await settle()
    const late = bridge.commands.slice(before)
    assert.deepEqual(late.map(m => [m.type, m.errorKey]), action === 'timeout' ? [['translation-error', 'timeout']] : [])
  }
})
