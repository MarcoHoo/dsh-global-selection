import test from 'node:test'
import assert from 'node:assert/strict'
import childProcess from 'node:child_process'
import { syncBuiltinESMExports } from 'node:module'
import { EventEmitter } from 'node:events'
import { PassThrough } from 'node:stream'
import { mkdtempSync, rmSync } from 'node:fs'
import { tmpdir } from 'node:os'
import path from 'node:path'

test('Selection and recording preferences reach the helper live and shutdown allows file finalization', async t => {
  const temp = mkdtempSync(path.join(tmpdir(), 'dsh-bridge-test-'))
  const previous = process.env.LOCALAPPDATA
  const child = new EventEmitter()
  const commands = []
  const timers = []
  let stopped = false
  t.mock.method(childProcess, 'spawn', executable => {
    assert.equal(path.basename(executable), 'dsh-screenkit.exe')
    return child
  })
  syncBuiltinESMExports()
  process.env.LOCALAPPDATA = temp
  try {
    const { apply, Config, name } = await import('../index.js')
    assert.equal(name, 'dsh-screenkit')
    const defaults = Config({})
    const root = path.join(temp, 'dsh-screenkit')
    assert.equal(defaults.pinSaveDir.get(), path.join(root, 'pin-history'))
    assert.equal(defaults.recordingSaveDir.get(), path.join(root, 'Recordings'))
    assert.equal(defaults.recordingQuality.get(), 'high')
    for (const recordingQuality of ['standard', 'high', 'original']) {
      assert.equal(Config({ recordingQuality }).recordingQuality.get(), recordingQuality)
    }
    t.mock.method(globalThis, 'setTimeout', (callback, delay) => {
      timers.push({ callback, delay })
      return { unref() {} }
    })
    // Allow 1.2 s for explicit PNG export, 1.8 s for pin history and 1.2 s
    // for translation history. The native watchdog fires before this fallback.
    for (const [states, timeout] of [
      [[], 6500],
      [['Preparing'], 18000],
      [['Running', 'Paused'], 18000],
      [['Running', 'Saving'], 18000],
      [['Running', 'Saving', 'Finished'], 6500],
    ]) {
      const effects = []
      const events = new EventEmitter()
      const ctx = { get() {}, on: events.on.bind(events), effect(create) { effects.push(create()) } }
      stopped = false
      Object.assign(child, {
        pid: 1, exitCode: null, killed: false, stdin: new PassThrough(), stdout: new PassThrough(),
        kill() { stopped = true },
      })
      child.stdin.on('data', chunk => commands.push(JSON.parse(chunk.toString())))
      let folder = defaults.recordingSaveDir.get()
      let quality = defaults.recordingQuality.get()
      let shortcut = defaults.recordingHotkey.get()
      let auto = defaults.autoCapture.get()
      apply(ctx, { ...defaults, autoCapture: { get: () => auto }, recordingSaveDir: { get: () => folder }, recordingQuality: { get: () => quality },
        recordingHotkey: { get: () => shortcut } })
      assert.equal(commands.at(-1).type, 'init')
      assert.equal(commands.at(-1).config.recordingHotkey, 'Alt+R')
      assert.equal(commands.at(-1).config.recordingSaveDir, folder)
      assert.equal(commands.at(-1).config.recordingQuality, 'high')
      assert.equal(commands.at(-1).config.autoCapture, true)
      auto = false
      events.emit('loader/volatile-update')
      assert.equal(commands.at(-2).type, 'config')
      assert.equal(commands.at(-2).config.autoCapture, false)
      quality = 'original'
      shortcut = 'Ctrl+Shift+R'
      events.emit('loader/volatile-update')
      assert.equal(commands.at(-2).config.recordingHotkey, shortcut)
      assert.equal(commands.at(-2).config.recordingQuality, quality)
      shortcut = ''
      folder = path.join(temp, '自定义 录屏')
      events.emit('loader/volatile-update')
      const update = commands.at(-2)
      assert.equal(update.type, 'config')
      assert.equal(update.config.autoCapture, false)
      assert.equal(update.config.recordingHotkey, '')
      assert.equal(update.config.recordingSaveDir, folder)
      assert.equal(update.config.recordingQuality, quality)
      assert.equal(update.config.pinSaveDir, defaults.pinSaveDir.get())
      for (const state of states) child.stdout.write(JSON.stringify({ type: 'recording-state', state }) + '\n')
      effects[0]()
      assert.equal(commands.at(-1).type, 'shutdown')
      assert.equal(timers.at(-1).delay, timeout)
      assert.equal(stopped, false)
      child.stdout.end()
      child.emit('exit', 0, null)
      timers.at(-1).callback()
      assert.equal(stopped, false, 'do not kill a helper that completed shutdown')
      child.removeAllListeners()
    }
  } finally {
    t.mock.restoreAll()
    syncBuiltinESMExports()
    if (previous === undefined) delete process.env.LOCALAPPDATA
    else process.env.LOCALAPPDATA = previous
    rmSync(temp, { recursive: true, force: true })
  }
})
