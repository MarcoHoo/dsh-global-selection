// Opt in with node --test test/translation-baseline.mjs. No real model or network.
// The mock clock makes the existing 30 ms throttle deterministic. The separate
// high-resolution clock measures local bridge work, including normal log writes.
import test from 'node:test'
import assert from 'node:assert/strict'
import { PROTOCOL, CAPABILITIES } from '../config/protocol.js'
import { startFixture, settle } from './helper-fixture.mjs'

const now = () => Number(process.hrtime.bigint()) / 1e6
const summarize = values => {
  const sorted = values.slice().sort((a, b) => a - b)
  const percentile = p => +sorted[Math.ceil(p * sorted.length) - 1].toFixed(3)
  return { medianMs: percentile(0.5), p95Ms: percentile(0.95) }
}

for (const patches of [false, true]) test('400 chunks of 10 characters, patches=' + patches, async t => {
  const first = [], done = []
  let start, firstMs, doneMs, updates, characters
  const bridge = await startFixture(t, {
    llm: {
      async prepareCall(route) {
        return {
          config: route,
          async *stream() {
            for (let i = 0; i < 400; i++) {
              bridge.advance(31)
              yield { type: 'text-delta', text: 'abcdefghij' }
            }
          },
        }
      },
    },
    onCommand(m) {
      if (m.type === 'translation-delta') {
        if (!updates++) firstMs = now() - start
        characters += m.text.length
      }
      if (m.type === 'translation-done') doneMs = now() - start
    },
  })
  bridge.ready(patches ? { protocol: PROTOCOL, capabilities: CAPABILITIES } : {})
  for (let i = -5; i < 40; i++) {
    bridge.commands.length = 0
    updates = characters = 0
    firstMs = doneMs = undefined
    start = now()
    bridge.current.send({ type: 'translate', id: String(i), text: 'fixture' })
    await settle()
    assert.ok(doneMs >= firstMs)
    assert.equal(bridge.commands.at(-1).text, 'abcdefghij'.repeat(400))
    assert.equal(updates, 400)
    assert.equal(characters, patches ? 4000 : 802000)
    if (i >= 0) { first.push(firstMs); done.push(doneMs) }
  }
  console.log(JSON.stringify({ samples: done.length, first: summarize(first), done: summarize(done), updates, characters }))
})
