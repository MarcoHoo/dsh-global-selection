// Exercise the real plugin entrypoint using two in-memory pipes and a local model.
import childProcess from 'node:child_process'
import { EventEmitter } from 'node:events'
import { mkdtempSync, rmSync } from 'node:fs'
import { syncBuiltinESMExports } from 'node:module'
import { tmpdir } from 'node:os'
import path from 'node:path'
import { PassThrough } from 'node:stream'
import { setImmediate } from 'node:timers/promises'

export const settle = () => setImmediate()

export async function startFixture(t, { llm, onCommand, spawnFailure } = {}) {
  const temp = mkdtempSync(path.join(tmpdir(), 'screenkit-helper-'))
  const previous = process.env.LOCALAPPDATA
  process.env.LOCALAPPDATA = temp
  const events = new EventEmitter()
  const effects = [], commands = [], children = [], warnings = [], errors = []
  const timers = new Set(), routes = new Map()
  const settings = { provider: 'fixture', model: 'modelA', translatePrompt: 'promptA {target}', reasoningEffort: 'low' }
  let clock = 0, attempts = 0
  const stop = () => effects[0]?.()
  t.after(() => {
    stop()
    t.mock.restoreAll()
    syncBuiltinESMExports()
    if (previous === undefined) delete process.env.LOCALAPPDATA
    else process.env.LOCALAPPDATA = previous
    rmSync(temp, { recursive: true, force: true })
  })
  t.mock.method(childProcess, 'spawn', () => {
    if (spawnFailure?.(++attempts)) throw new Error('fixture spawn')
    const child = Object.assign(new EventEmitter(), {
      pid: children.length + 1, exitCode: null, killed: false,
      stdin: new PassThrough(), stdout: new PassThrough(),
      send(message) { this.stdout.write(JSON.stringify(message) + '\n') },
      exit(code = 1) { this.exitCode = code; this.stdout.end(); this.emit('exit', code, null) },
    })
    children.push(child)
    child.stdin.on('data', data => {
      const message = JSON.parse(data.toString())
      commands.push(message)
      onCommand?.(message)
    })
    return child
  })
  syncBuiltinESMExports()
  // Keep index.js's module-level log path inside this specific test directory.
  const { apply } = await import('../index.js?fixture=' + encodeURIComponent(temp))
  t.mock.method(globalThis.performance, 'now', () => clock)
  t.mock.method(Date, 'now', () => 500000 + clock)
  t.mock.method(globalThis, 'setTimeout', (callback, delay) => {
    const timer = { callback, delay, unref() {} }
    timers.add(timer)
    return timer
  })
  t.mock.method(globalThis, 'clearTimeout', timer => timers.delete(timer))
  apply({
    get(key) { if (key === 'llm') return llm },
    on: events.on.bind(events),
    logger: { warn: line => warnings.push(line), error: line => errors.push(line) },
    effect(create) { effects.push(create()) },
    inject(_, register) {
      register({ effect: create => create(), connection: { fetch: { register: route => routes.set(route.path, route) } } })
    },
  }, settings)
  return {
    commands, children, timers, warnings, errors, stop,
    status() {
      const route = routes.get('/api/dsh-screenkit.hotkeys')
      return route.fetch(new Request('http://localhost' + route.path))
    },
    get current() { return children.at(-1) },
    ready(details = {}) { this.current.send({ type: 'ready', pid: this.current.pid, ...details }) },
    rules(body) {
      const route = routes.get('/api/dsh-screenkit.compatibility')
      const options = body ? { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(body) } : {}
      return route.fetch(new Request('http://localhost' + route.path, options))
    },
    change(overrides) { Object.assign(settings, overrides); events.emit('loader/volatile-update') },
    advance(ms) { clock += ms },
    fireNext() {
      const [timer] = timers
      if (!timer) return null
      timers.delete(timer)
      clock += timer.delay
      timer.callback()
      return timer.delay
    },
  }
}
