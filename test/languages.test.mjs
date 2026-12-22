import test from 'node:test'
import assert from 'node:assert/strict'
import { execFileSync } from 'node:child_process'
import { readFileSync, readdirSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import vm from 'node:vm'
import { resolveUiLanguage, UI_LANGUAGES } from '../languages.js'
import { normalizeConfig, helperConfig, friendlyError } from '../logic.js'

const file = path => new URL('../' + path, import.meta.url)
const read = path => readFileSync(file(path), 'utf8')
const messages = code => JSON.parse(read('i18n/' + code + '.json'))
const locales = Object.keys(UI_LANGUAGES)

test('plugin titles match the tray and README in Chinese and English', () => {
  for (const [lang, code, doc, other] of [
    ['en', 'en-US', 'README.md', 'README.zh.md'],
    ['zh', 'zh-CN', 'README.zh.md', 'README.md'],
  ]) {
    const { title } = JSON.parse(read('locale/' + lang + '.json')).meta
    assert.equal(messages(code).appTitle, title)
    const guide = read(doc)
    assert.ok(guide.startsWith('# ' + title + ' · '))
    assert.ok(guide.includes('](' + other + ')'))
  }
})

test('all 66 language files are complete and the generated settings script is current', () => {
  assert.equal(locales.length, 66)
  assert.deepEqual(readdirSync(file('i18n')).sort(), locales.map(code => code + '.json').sort())
  execFileSync(process.execPath, [fileURLToPath(file('scripts/build-languages.mjs')), '--check'])
  const english = messages('en-US')
  for (const code of locales) {
    const data = messages(code)
    assert.deepEqual(Object.keys(data).sort(), Object.keys(english).sort(), code)
    for (const key of ['promptHint', 'promptPlaceholder']) assert.ok(data[key].includes('{target}'), code + '/' + key)
    assert.equal(data.hotkeyDuplicate.split('{0}').length, 2, code + '/hotkeyDuplicate')
    for (const key of locales) assert.ok(data['target.' + key]?.trim(), code + '/' + key)
    assert.notEqual(data.heroOn, data.heroOff, code)
    assert.notEqual(data.pinHistoryShortenCancel, data.pinHistoryShortenConfirm, code)
    assert.notEqual(data.translate, data.copy, code)
    assert.ok(!Object.values(data).some(text => text.includes('\uFFFD')), code)
  }
  for (const name of readdirSync(file('native/src')).filter(name => name.endsWith('.cs'))) {
    const source = read('native/src/' + name)
    for (const [, key] of source.matchAll(/UiText\.(?:T|Shortcut|Status)\("(\w+)"(?!\s*\+)/g)) {
      assert.ok(english[key], name + '/' + key)
    }
  }
  for (const error of ['timeout', '401', 'network', '429', 'no translation model', 'unknown']) {
    assert.ok(english[friendlyError(new Error(error), key => key)], error)
  }
})

test('system locales, script and region variants and old configurations resolve consistently', () => {
  assert.equal(normalizeConfig({}).uiLanguage, 'auto')
  for (const bad of [null, 42, {}, '__proto__', 'xx', ['fr-FR']]) {
    assert.equal(normalizeConfig({ uiLanguage: bad }).uiLanguage, 'auto')
  }
  for (const [system, expected] of Object.entries({
    zh: 'zh-CN', zh_SG: 'zh-CN', 'zh-Hant': 'zh-TW', 'zh-Hant-HK': 'zh-HK',
    'zh-MO': 'zh-HK', 'es-MX': 'es-419', es: 'es-ES', fr: 'fr-FR', 'hi-Latn-IN': 'hi-Latn',
    'en-GB': 'en-US', 'fil-PH': 'tl', 'no-NO': 'nb-NO', 'ar-EG': 'ar', unknown: 'en-US',
  })) assert.equal(resolveUiLanguage('auto', system), expected, system)
  const original = { targetLanguage: 'ko', translatePrompt: 'Original {target}', model: 'unchanged' }
  for (const code of locales) {
    const config = normalizeConfig({ ...original, uiLanguage: code })
    assert.deepEqual(config, { ...normalizeConfig(original), uiLanguage: code })
    assert.deepEqual(helperConfig(config), { ...helperConfig(original), uiLanguage: code })
    assert.equal(resolveUiLanguage('auto', code), code)
  }
})

// Exercise the plugin's actual registration and settings page without a live DSH session.
function settingsPage(desktopFiles) {
  let page
  const id = JSON.parse(read('package.json')).name
  const react = {
    createElement: (type, props, ...children) => ({ type, props, children }),
    useState: value => [value, () => {}], useRef: current => ({ current }),
    useCallback: fn => fn, useEffect() {}, useMemo: fn => fn(),
    useSyncExternalStore: (_, readSnapshot) => readSnapshot(),
  }
  const ctx = {
    effect: f => f(), locale: { register: ns => assert.equal(ns, id) },
    remote: { desktopFiles },
    inject: (names, fn) => {
      if (names.includes('configForms') || (desktopFiles && names.includes('remote.desktopFiles'))) fn(ctx)
    },
    configForms: {
      get: row => assert.equal(row, id),
      whileServed: (rows, fn) => { assert.deepEqual([...rows], [id]); return fn() },
    },
    slots: {
      inject: (_, fn) => fn(),
      register: (slot, component) => {
        assert.equal(slot.key, id)
        assert.equal(slot.locale, id)
        page = component
      },
    },
  }
  const load = entry => {
    assert.equal(entry.id, id)
    entry.factory(() => react).apply(ctx)
  }
  vm.runInNewContext(read('client.js'), { window: { __ModuleLoader__: { load } }, AbortController, setTimeout })
  return page
}

test('bundle, settings page and packaged Windows helper share the plugin ID', () => {
  const pkg = JSON.parse(read('package.json'))
  assert.equal(pkg.name, 'dsh-screenkit')
  const patch = read(pkg.dsh.bundle.patch)
  assert.equal(patch.match(/- id: (\S+)/)?.[1], pkg.name)
  assert.equal(patch.match(/name: '([^']+)'/)?.[1], pkg.name)
  assert.equal(typeof settingsPage(), 'function')
  for (const suffix of ['.exe', '.exe.config']) {
    const helper = pkg.name + suffix
    assert.ok(pkg.files.includes('native/' + helper))
    assert.ok(readdirSync(file('native')).includes(helper))
  }
})

test('recording shortcut defaults to Alt+R, validates edits and allows disabling', async () => {
  const render = settingsPage()
  const value = { uiLanguage: 'zh-CN', screenshotHotkey: 'Alt+Q' }
  const row = (writable = true) => {
    const root = render({ configForm: {
      getSnapshot: () => ({ value, writable }),
      set(key, next) { value[key] = next; return true },
    } })
    const rec = root.children.find(node => node?.props?.['aria-labelledby'] === 'dsh-screenkit-recording-title')
    return rec.children[1].children.find(node => node.props.label === '录屏快捷键').props
  }
  assert.equal(row().value, 'Alt+R')
  assert.equal(await row().onCommit('R'), false)
  assert.equal(await row().onCommit(' Alt+Shift+R '), true)
  assert.equal(row().value, 'Alt+Shift+R')
  assert.equal(await row(false).onCommit('F9'), false)
  assert.equal(await row().onCommit('  '), true)
  assert.equal(row().value, '')
  assert.equal(value.screenshotHotkey, 'Alt+Q')
})

test('hotkey settings reject aliases of enabled bindings, record chords, cancel edits and reset in one mutation', async () => {
  const render = settingsPage()
  const value = {
    uiLanguage: 'zh-CN', hotkey: 'Ctrl+Alt+A', screenshotHotkey: 'Alt+PageDown', recordingHotkey: 'F9',
    pinHotkey: 'Ctrl+Equals', pinClickThroughHotkey: 'Win+F8', model: 'unchanged',
  }
  const changes = []
  const mutations = []
  const page = (writable = true) => render({ configForm: {
    getSnapshot: () => ({ value, writable, status: 'ready' }),
    set: (field, next) => { changes.push([field, next]); value[field] = next; return true },
    mutate: ops => { mutations.push(ops); return true },
  } })
  function find(root, predicate) {
    if (!root || typeof root !== 'object') return
    if (predicate(root)) return root
    for (const child of root.children || []) {
      const match = find(child, predicate)
      if (match) return match
    }
  }
  const row = field => find(page(), node => node.props?.field === field)
  const commit = text => row('recordingHotkey').props.onCommit(text)
  for (const clash of ['option + Control + a', 'PGDN+Alt', 'CTRL+Plus', 'Ctrl+=', 'meta+f8']) {
    assert.equal(await commit(clash), false, clash)
  }
  for (const bad of ['Ctrl', 'Ctrl++A', 'K', 'F25', 'Ctrl+X+Y', 'Alt+F01']) assert.equal(await commit(bad), false)
  assert.equal(changes.length, 0)
  value.enabled = false
  assert.equal(await commit('Ctrl+Alt+A'), true)
  value.enabled = true
  const editor = () => {
    const element = row('recordingHotkey')
    return find(element.type(element.props), node => node.type === 'input').props
  }
  const press = (input, key, code, modifiers = {}) => input.onKeyDown({
    key, code, ...modifiers, currentTarget: { blur: input.onBlur }, preventDefault() {}, stopPropagation() {},
  })
  const first = editor()
  press(first, 'Control', 'ControlLeft', { ctrlKey: true })
  press(first, 'b', 'KeyB', { ctrlKey: true, shiftKey: true })
  press(first, 'Escape', 'Escape')
  assert.equal(changes.length, 1)
  for (const [key, code, mods, expected] of [
    ['j', 'KeyJ', { ctrlKey: true, altKey: true }, 'Ctrl+Alt+J'],
    ['F16', 'F16', {}, 'F16'], ['ArrowRight', 'ArrowRight', { metaKey: true }, 'Win+Right'],
    ['+', 'Equal', { ctrlKey: true, shiftKey: true }, 'Ctrl+Shift+Equals'],
    ['Backspace', 'Backspace', {}, ''],
  ]) {
    const input = editor()
    press(input, key, code, mods)
    press(input, 'Enter', 'Enter')
    assert.deepEqual(changes.at(-1), ['recordingHotkey', expected])
  }
  const reset = writable => find(page(writable), node => node.type === 'button' && node.children[0] === '恢复默认快捷键')
  assert.equal(reset(false).props.disabled, true)
  reset(true).props.onClick()
  assert.equal(mutations.length, 1)
  assert.equal(mutations[0].length, 5)
  assert.ok(mutations[0].every(op => op.op === 'set' && op.path.length === 1))
  assert.deepEqual(Object.fromEntries(mutations[0].map(op => [op.path[0], op.value])), {
    hotkey: 'Alt+Shift+T', screenshotHotkey: 'Alt+Q', pinHotkey: 'Alt+W', recordingHotkey: 'Alt+R', pinClickThroughHotkey: '',
  })
  assert.equal(value.model, 'unchanged')
})

test('recording quality buttons save the preference and reflect it on the next render', () => {
  const render = settingsPage()
  const value = { uiLanguage: 'zh-CN' }
  const writes = []
  const buttons = (writable = true) => {
    const root = render({ configForm: {
      getSnapshot: () => ({ value, writable }),
      set(key, next) { writes.push([key, next]); value[key] = next; return true },
    } })
    const rec = root.children.find(node => node?.props?.['aria-labelledby'] === 'dsh-screenkit-recording-title')
    const row = rec.children[1].children.find(node => node.props.label === '默认录制清晰度')
    assert.ok(row.props.hint.includes('GIF'))
    const group = row.type(row.props).children[1].children[0]
    return group.children[0]
  }
  assert.deepEqual(Array.from(buttons(), button => button.children[0]), ['标清', '高清', '原画'])
  assert.equal(buttons()[1].props['aria-pressed'], true)
  for (const [index, quality] of [[0, 'standard'], [2, 'original'], [1, 'high']]) {
    buttons()[index].props.onClick()
    assert.deepEqual(writes.pop(), ['recordingQuality', quality])
    assert.equal(buttons()[index].props['aria-pressed'], true)
  }
  value.recordingQuality = 'invalid'
  assert.equal(buttons()[1].props['aria-pressed'], true)
  buttons(false)[0].props.onClick()
  assert.equal(writes.length, 0)
})

test('recording and screenshot settings save and open separate folders', async () => {
  const opened = [], writes = []
  const render = settingsPage({ open({ path }) { opened.push(path); return { ok: true } } })
  const value = { uiLanguage: 'zh-CN', pinSaveDir: 'C:\\Pins', recordingSaveDir: 'C:\\Recordings' }
  const root = render({ configForm: {
    getSnapshot: () => ({ value, writable: true }),
    set(key, path) { writes.push([key, path]); return true },
  } })
  const pathRow = id => root.children.find(node => node?.props?.['aria-labelledby'] === id)
    .children[1].children.find(node => node?.props?.inputClass === 'is-path').props
  const video = pathRow('dsh-screenkit-recording-title')
  const pin = pathRow('dsh-screenkit-screenshot-title')
  assert.equal(video.label, '录屏默认保存路径')
  assert.equal(video.value, value.recordingSaveDir)
  assert.equal(pin.value, value.pinSaveDir)
  for (const invalid of ['', 'relative', 'D:relative', 'D:\\a*b', '\\\\server']) {
    assert.equal(await video.onCommit(invalid), false)
  }
  await video.onAction(value.recordingSaveDir)
  await pin.onAction(value.pinSaveDir)
  assert.deepEqual(opened, [value.recordingSaveDir, value.pinSaveDir])
  assert.deepEqual(writes, [])
  assert.equal(await video.onCommit('  D:\\我的 录屏  '), true)
  assert.equal(await pin.onCommit('E:\\Pins'), true)
  await video.onAction('\\\\server\\share\\Video')
  assert.deepEqual(writes, [
    ['recordingSaveDir', 'D:\\我的 录屏'], ['pinSaveDir', 'E:\\Pins'],
    ['recordingSaveDir', '\\\\server\\share\\Video'],
  ])
  assert.equal(opened.at(-1), '\\\\server\\share\\Video')
})

test('plugin settings follow the selected language independently of DSH', () => {
  const render = settingsPage()
  const recording = JSON.parse(read('native/assets/recording.json'))
  assert.deepEqual(Object.keys(recording).sort(), [...locales].sort())
  const writes = []
  for (const uiLanguage of locales) {
    const configForm = {
      getSnapshot: () => ({ value: { uiLanguage, targetLanguage: 'ko' }, writable: true }),
      set: (key, value) => { writes.push([key, value]); return true },
    }
    const root = render({ configForm, t: () => 'Host language' })
    assert.equal(root.props.lang, uiLanguage)
    const rec = root.children.find(node => node?.props?.['aria-labelledby'] === 'dsh-screenkit-recording-title')
    const folder = rec.children[1].children.find(node => node?.props?.inputClass === 'is-path')
    const shortcut = rec.children[1].children.find(node => node?.props?.inputClass === 'is-short').props
    assert.equal(shortcut.label, recording[uiLanguage].hotkeyLabel)
    assert.equal(shortcut.hint, recording[uiLanguage].hotkeyHint)
    assert.equal(shortcut.value, 'Alt+R')
    assert.equal(folder.props.label, recording[uiLanguage].saveDirLabel)
    assert.ok(folder.props.hint.includes('Recordings'))
    assert.ok(recording[uiLanguage].gifSilent.includes('GIF'))
    const quality = rec.children[1].children.find(node => node.props.options).props
    assert.equal(quality.label, recording[uiLanguage].qualityLabel)
    assert.equal(quality.value, 'high')
    assert.equal(quality.options.length, 3)
    assert.ok(quality.options.every(option => option.label?.trim()))
    assert.equal(root.props.dir, ['ar', 'fa', 'ur'].includes(uiLanguage) ? 'rtl' : 'ltr')
    const row = root.children.find(node => node?.props?.className?.includes('dsh-screenkit-languageCard')).children[0]
    const strings = messages(uiLanguage)
    for (const key of ['heroTitle', 'languageLabel', 'toolbarTimeoutLabel', 'toolbarTimeoutHint', 'toolbarTimeoutInvalid', 'targetLabel', 'screenshotHotkeyLabel', 'pinHistoryShortenMessage']) {
      assert.equal(row.props.t(key), strings[key], uiLanguage + '/' + key)
    }
    const picker = row.type(row.props)
    assert.ok(JSON.stringify(picker).includes(UI_LANGUAGES[uiLanguage]))
    const selection = root.children.find(node => node?.props?.className === 'dsh-screenkit-group')
    const controls = selection.children.find(node => node?.props?.className?.includes('dsh-screenkit-selectionCard')).children
    const timeout = controls.find(node => node?.props?.label === strings.toolbarTimeoutLabel)
    assert.equal(timeout.props.value, '10')
    timeout.props.onCommit('0')
    assert.deepEqual(writes.pop(), ['toolbarTimeoutSeconds', 0])
    timeout.props.onCommit('15')
    assert.deepEqual(writes.pop(), ['toolbarTimeoutSeconds', 15])
    timeout.props.onCommit('-1')
    assert.equal(writes.length, 0)
    const target = controls.find(node => node?.props?.target === true)
    assert.equal(target.props.value, 'ko-KR')
    const manual = target.type(target.props)
    assert.ok(JSON.stringify(manual).includes(strings['target.ko-KR']))
    const automatic = target.type({ ...target.props, value: 'auto' })
    assert.ok(JSON.stringify(automatic).includes(strings['target.' + uiLanguage]))
    target.props.onChange(uiLanguage)
    assert.deepEqual(writes.pop(), ['targetLanguage', uiLanguage])
    row.props.onChange('auto')
    assert.deepEqual(writes.pop(), ['uiLanguage', 'auto'])
  }
})
