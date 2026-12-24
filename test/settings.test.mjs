import assert from 'node:assert/strict'
import { test } from 'node:test'
import { join } from 'node:path'
import { createConfigSchema } from '../config/host-schema.js'
import {
  DEFAULTS, HOTKEY_FIELDS, NATIVE_FIELDS, PIN_HISTORY_RETENTION_VALUES, SETTINGS, helperConfig, inRange, normalizeConfig, shortensRetention,
} from '../config/settings.js'
import { FUNCTION_KEYS, MODIFIERS, NAMED_KEYS } from '../config/hotkeys.js'
import { chordName, eventChord, hotkeyProblem } from '../client/hotkeys.js'
import { LEGACY_TARGETS } from '../languages.js'
import { nativeSettings } from '../scripts/native-settings.mjs'

test('host schema and editor enumerate the same fields and honor defaults and legacy targets', () => {
  const schema = createConfigSchema('data')
  const empty = schema({})
  assert.deepEqual(Object.keys(empty), Object.keys(SETTINGS))
  assert.deepEqual(normalizeConfig({}, { editing: true }), DEFAULTS)
  for (const [key, spec] of Object.entries(SETTINGS)) {
    assert.ok(Object.isFrozen(spec), key)
    const fallback = spec.directory ? join('data', spec.directory) : spec.default
    assert.equal(empty[key].get(), fallback, key)
    for (const value of spec.values || []) {
      assert.equal(schema({ [key]: value })[key].get(), value, key)
      assert.equal(normalizeConfig({ [key]: value })[key], value, key)
    }
  }
  for (const [alias, expected] of Object.entries(LEGACY_TARGETS)) {
    const saved = schema({ targetLanguage: alias }).targetLanguage.get()
    for (const editing of [false, true]) {
      assert.equal(normalizeConfig({ targetLanguage: saved }, { editing }).targetLanguage, expected)
    }
  }
})

test('editor and host accept exactly the same integer boundaries', () => {
  for (const [key, spec] of Object.entries(SETTINGS)) {
    if (spec.type !== 'integer') continue
    assert.ok(inRange(spec, spec.default))
    for (const n of [spec.min, spec.max, spec.min - 1, spec.max + 1, 1.5, '6', NaN, Infinity, true, null]) {
      const valid = n === spec.min || n === spec.max
      assert.equal(inRange(spec, n), valid, key)
      for (const editing of [false, true]) {
        assert.equal(normalizeConfig({ [key]: n }, { editing })[key], valid ? n : spec.default, key)
      }
    }
  }
})

test('drafts preserve text, long recording paths and whitespace without exporting host settings', () => {
  const raw = Object.freeze({
    pinSaveDir: '  C:\\Shots  ', recordingSaveDir: 'D:\\' + 'projects\\'.repeat(65) + 'videos',
    translatePrompt: '  {target}\n', provider: ' provider ', model: ' model ', reasoningEffort: ' high ',
    hotkey: '  Alt+X ', screenshotTextFontFamily: '   ', rules: { app: 'off' }, paused: ['demo'],
  })
  const draft = normalizeConfig(raw, { editing: true })
  const host = normalizeConfig(raw)
  const helper = helperConfig(raw)
  assert.equal(draft.hotkey, raw.hotkey)
  assert.equal(draft.provider, raw.provider)
  assert.equal(host.provider, 'provider')
  assert.equal(host.translatePrompt, raw.translatePrompt)
  assert.equal(helper.recordingSaveDir, raw.recordingSaveDir)
  assert.equal(helper.pinSaveDir, 'C:\\Shots')
  assert.equal(helper.hotkey, 'Alt+X')
  assert.equal(helper.screenshotTextFontFamily, DEFAULTS.screenshotTextFontFamily)
  assert.deepEqual(Object.keys(helper), NATIVE_FIELDS)
  const generated = nativeSettings()
  for (const key of ['model', 'provider', 'translatePrompt', 'reasoningEffort', 'rules', 'paused']) {
    assert.ok(!Object.hasOwn(helper, key))
    assert.ok(!generated.includes(JSON.stringify(key)))
  }
  for (const key of NATIVE_FIELDS) assert.ok(generated.includes(JSON.stringify(key)), key)
  for (const [key, spec] of Object.entries(SETTINGS)) {
    if (!spec.maxLength) continue
    const long = 'x'.repeat(spec.maxLength + 1)
    assert.equal(normalizeConfig({ [key]: long })[key].length, spec.maxLength, key)
  }
})

test('each shortcut has a unique display order, a boolean switch and an unambiguous default', () => {
  const positions = new Set()
  for (const key of HOTKEY_FIELDS) {
    const { order, enabledBy } = SETTINGS[key]
    assert.equal(SETTINGS[enabledBy].type, 'boolean')
    assert.ok(Number.isInteger(order) && !positions.has(order))
    positions.add(order)
    assert.equal(hotkeyProblem(DEFAULTS, {}, key, DEFAULTS[key]), null)
    assert.equal(hotkeyProblem(DEFAULTS, {}, key, ''), null)
    const other = HOTKEY_FIELDS.find(k => k !== key && DEFAULTS[k])
    assert.deepEqual(hotkeyProblem(DEFAULTS, {}, key, DEFAULTS[other]), { status: 'duplicate', conflictWith: other })
    assert.equal(hotkeyProblem({ ...DEFAULTS, [enabledBy]: false }, {}, key, DEFAULTS[other]), null)
  }
})

test('modifier, punctuation, function and virtual key aliases normalize consistently', () => {
  const aliases = new Set()
  for (const [name, code, ...others] of [...MODIFIERS, ...NAMED_KEYS]) {
    const modifier = MODIFIERS.some(row => row[0] === name)
    assert.ok(Number.isInteger(code) && code > 0 && code <= 0xff)
    for (const alias of [name, ...others]) {
      assert.ok(!aliases.has(alias.toLowerCase()), alias)
      aliases.add(alias.toLowerCase())
      assert.equal(chordName(modifier ? alias + '+q' : 'Ctrl+' + alias), modifier ? name + '+Q' : 'Ctrl+' + name)
    }
  }
  for (let i = 1; i <= FUNCTION_KEYS; i++) assert.equal(chordName('f' + i), 'F' + i)
  for (const spec of ['A', 'F0', 'F01', 'F' + (FUNCTION_KEYS + 1), 'Ctrl++F2', 'Alt+Shift', 'Win+A+B']) {
    assert.equal(chordName(spec), null, spec)
  }
  assert.equal(eventChord({ code: 'KeyQ', key: 'a', altKey: true, ctrlKey: true }), 'Ctrl+Alt+A')
  assert.equal(eventChord({ code: 'ArrowUp', shiftKey: true, metaKey: true }), 'Shift+Win+Up')
  assert.equal(eventChord({ code: 'ControlLeft', ctrlKey: true }), '')
})

test('only shortening retention asks for confirmation, including changes from forever', () => {
  const choices = PIN_HISTORY_RETENTION_VALUES
  for (const [i, current] of choices.entries()) {
    for (const [j, next] of choices.entries()) {
      assert.equal(shortensRetention(current, next), j < i, current + ' to ' + next)
    }
  }
  assert.equal(shortensRetention('forever', '7d'), true)
  assert.equal(shortensRetention('1d', 'forever'), false)
})
