import test from 'node:test'
import assert from 'node:assert/strict'
import { execFileSync } from 'node:child_process'
import { readFileSync, readdirSync } from 'node:fs'
import { fileURLToPath } from 'node:url'
import vm from 'node:vm'
import { resolveUiLanguage, UI_LANGUAGES } from '../languages.js'
import { Config } from '../index.js'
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
    assert.equal(data.hotkeyPlaceholder, 'Alt+A', code + '/hotkeyPlaceholder')
    assert.ok(!data.hotkeyHint.includes('Alt+Shift+T'), code + '/hotkeyHint')
    for (const key of locales) assert.ok(data['target.' + key]?.trim(), code + '/' + key)
    assert.notEqual(data.heroOn, data.heroOff, code)
    assert.notEqual(data.pinHistoryShortenCancel, data.pinHistoryShortenConfirm, code)
    assert.notEqual(data.translate, data.copy, code)
    assert.ok(!Object.values(data).some(text => text.includes('\uFFFD')), code)
  }
  for (const name of readdirSync(file('native/src'), { recursive: true }).filter(name => name.endsWith('.cs'))) {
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
function settingsPage(desktopFiles, react = {}, fetch) {
  let page
  const id = JSON.parse(read('package.json')).name
  // Expand layout-only sections, leaving interactive children available to
  // the individual tests for focused state and effect simulation.
  const layout = new Set(['GeneralSettings', 'HotkeyTools', 'TranslationSettings', 'ScreenshotSettings',
    'PinSettings', 'RecordingSettings', 'SaveDirRow'])
  Object.assign(react, {
    Fragment: Symbol('Fragment'),
    createElement(type, props, ...children) {
      if (layout.has(type?.name)) return type(props)
      return { type, props, children: children.flatMap(node => node?.type === react.Fragment ? node.children : [node]) }
    },
    useState: value => react.stateFor ? react.stateFor(value) : [value, () => {}], useRef: current => ({ current }),
    useCallback: fn => fn, useEffect: setup => react.effectFor?.(setup), useMemo: fn => fn(),
    useSyncExternalStore: (_, readSnapshot) => readSnapshot(),
  })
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
    entry.factory(name => { assert.equal(name, 'react'); return react }).apply(ctx)
  }
  const events = { addEventListener() {}, removeEventListener() {} }
  vm.runInNewContext(read('client.js'), {
    window: { ...events, __ModuleLoader__: { load } }, document: events, AbortController, setTimeout, clearTimeout, fetch,
  })
  return page
}

test('settings show a reload notice only after the restart limit is reached', async () => {
  const react = {}
  const english = JSON.parse(read('i18n/en-US.json'))
  for (const stopped of [false, true]) {
    const render = settingsPage(null, react, async () =>
      Response.json(stopped ? { error: 'helper-stopped' } : null, { status: 503 }))
    const state = []
    let index = 0, effect
    react.stateFor = initial => {
      const i = index++
      if (!(i in state)) state[i] = initial
      return [state[i], value => { state[i] = value }]
    }
    react.effectFor = setup => { if (!effect) effect = setup }
    const page = () => render({ configForm: {
      getSnapshot: () => ({ value: { uiLanguage: 'en-US' }, writable: true, status: 'ready' }),
    } })
    page()
    const dispose = effect()
    try {
      await new Promise(resolve => setImmediate(resolve))
      index = 0
      const html = JSON.stringify(page())
      assert.equal(html.includes(english.helperStopped), stopped)
      if (stopped) assert.ok(!html.includes(english.hotkeyRetry))
    } finally { dispose() }
  }
})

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

test('app compatibility panel displays paused apps, respects read-only mode and submits revision-bound changes', async () => {
  const sent = []
  const catalog = [
    { key: ':wps', label: 'WPS Office', locked: false, members: ['wps', 'et', 'wpp'] },
    { key: ':fixture', label: 'Protected fixture', locked: true, members: ['fixture'] },
  ]
  const state = { catalog, revision: 'a'.repeat(32), mode: 'safe', protect: true, storageError: false,
    rules: { sample: 'manual', ':wps': 'off', et: 'auto' }, paused: ['sample'] }
  const react = {}
  const page = settingsPage(null, react, async (url, init) => {
    assert.equal(url, 'api/dsh-screenkit.compatibility')
    sent.push(JSON.parse(init.body))
    return Response.json({ state, error: null })
  })
  const root = page({ configForm: { getSnapshot: () => ({ value: { uiLanguage: 'zh-CN' }, writable: true }) } })
  const section = root.children.find(node => node?.props?.['aria-labelledby'] === 'dsh-screenkit-selection-translation-title')
  const panel = section.children.find(node => node?.type?.name === 'CompatibilitySettings')
  assert.ok(panel)
  const render = (disabled, confirming = false, target = '', name = 'example.exe') => {
    const values = [true, state, false, '', confirming, name, 'auto', target]
    react.stateFor = initial => [values.length ? values.shift() : initial, () => {}]
    const nodes = []
    function visit(node) {
      if (Array.isArray(node)) return node.forEach(visit)
      if (!node || typeof node !== 'object') return
      nodes.push(node)
      node.children?.forEach(visit)
    }
    visit(panel.type({ ...panel.props, disabled }))
    return nodes
  }
  const readOnly = render(true)
  for (const node of readOnly.filter(n => ['select', 'input', 'button'].includes(n.type))) assert.ok(node.props.disabled)
  const nodes = render(false)
  const button = title => nodes.find(n => n.type === 'button' && n.children.includes(title))
  const folds = nodes.filter(n => n.props?.className === 'dsh-screenkit-policyFold')
  assert.equal(folds.length, 2)
  assert.ok(folds.every(n => !n.props.open))
  assert.equal(folds[0].children[0].children[1], '内置保护规则')
  assert.match(JSON.stringify(folds[0]), /Protected fixture/)
  assert.doesNotMatch(JSON.stringify(folds[0]), /"type":"(?:select|button)"/)
  const previousCatalog = state.catalog
  state.catalog = catalog.filter(group => !group.locked)
  const current = render(false)
  assert.equal(current.filter(n => n.props?.className === 'dsh-screenkit-policyFold').length, 1)
  assert.ok(!JSON.stringify(current).includes('内置保护规则'))
  assert.ok(current.some(n => n.children.includes('自动暂停的应用')))
  state.catalog = previousCatalog
  assert.equal(folds[1].children[0].children[1], '自动暂停的应用')
  assert.match(JSON.stringify(folds[1]), /sample\.exe/)
  assert.ok(nodes.some(n => n.children.includes('WPS Office · 禁止取词')))
  assert.ok(nodes.some(n => n.type === 'select' && n.props['aria-label'] === 'WPS Office' && n.props.value === 'off'))
  assert.ok(!JSON.stringify(nodes).includes(':wps.exe'))
  const selectedGroup = render(false, false, ':wps', '')
  assert.ok(!selectedGroup.some(n => n.type === 'input' || n.type?.name === 'ProgramField'))
  assert.equal(readOnly.find(n => n.type?.name === 'ProgramField').props.disabled, true)
  assert.equal(nodes.filter(n => n.props?.className?.includes('dsh-screenkit-policyRule')).length, 3)
  const field = nodes.find(n => n.type?.name === 'ProgramField')
  let picked, selectedRule
  react.stateFor = () => ['above', () => {}]
  const picker = field.type({ ...field.props, onChange: name => { picked = name }, setRule: rule => { selectedRule = rule } })
  const [input, toggle, menu] = picker.children
  assert.equal(toggle.props['aria-label'], '正在运行的程序')
  input.props.onChange({ target: { value: 'manual.exe' } })
  assert.equal(picked, 'manual.exe')
  const values = [['Reader.exe', 'Sample.exe', 'Example.exe'], 0, 'AMp', 0]
  react.stateFor = () => [values.shift(), () => {}]
  const search = menu.type(menu.props)
  assert.equal(search.type.name, 'SearchableSelect')
  const popup = search.type(search.props)
  const choices = popup.children.find(n => n?.props?.role === 'listbox').children[0]
  assert.deepEqual(Array.from(choices, n => n.props.key), ['Sample.exe', 'Example.exe'])
  choices[0].props.onClick()
  assert.equal(picked, 'Sample.exe')
  assert.equal(selectedRule, 'manual')
  assert.equal(sent.length, 0, 'picking a program does not commit the rule')
  await selectedGroup.find(n => n.type === 'button' && n.children.includes('保存')).props.onClick()
  await render(false, false, '', '  WPS Office ').find(n => n.type === 'button' && n.children.includes('保存')).props.onClick()
  assert.ok(nodes.some(n => n.props?.label === '默认取词策略' && n.props.value === 'safe'))
  assert.ok(nodes.some(n => n.type === 'select' && n.props['aria-label'] === 'sample.exe' && n.props.value === 'manual'))
  await button('继续划词').props.onClick()
  await nodes.find(n => n.type === 'select' && n.props['aria-label'] === 'sample.exe').props.onChange({ target: { value: '' } })
  await button('保存').props.onClick()
  button('恢复默认规则').props.onClick()
  assert.equal(sent.length, 5)
  await render(false, true).find(n => n.type === 'button' && n.children.includes('恢复默认规则')).props.onClick()
  assert.deepEqual(sent, [
    { action: 'set', revision: state.revision, app: ':wps', value: 'auto' },
    { action: 'set', revision: state.revision, app: ':wps', value: 'auto' },
    { action: 'resume', revision: state.revision, app: 'sample' },
    { action: 'remove', revision: state.revision, app: 'sample' },
    { action: 'set', revision: state.revision, app: 'example.exe', value: 'auto' },
    { action: 'reset', revision: state.revision },
  ])
})

test('the unreleased WPS switch is absent and ignored even if an old draft supplied it', () => {
  const raw = { wpsCapture: false, uiLanguage: 'zh-CN' }
  for (const value of [Config({}), normalizeConfig(raw), helperConfig(normalizeConfig(raw))])
    assert.equal(Object.hasOwn(value, 'wpsCapture'), false)
  const root = settingsPage()({ configForm: { getSnapshot: () => ({ value: raw, writable: true }) } })
  assert.ok(!JSON.stringify(root).includes('在 WPS 中启用划词'))
  const section = root.children.find(node => node?.props?.['aria-labelledby'] === 'dsh-screenkit-selection-translation-title')
  assert.ok(section.children.some(node => node?.type?.name === 'CompatibilitySettings'))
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
  const previous = value.hotkey
  delete value.hotkey
  assert.equal(row('hotkey').props.value, 'Alt+A')
  assert.equal(Config({}).hotkey.get(), 'Alt+A')
  value.hotkey = previous
  assert.equal(row('hotkey').props.value, previous)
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
    hotkey: 'Alt+A', screenshotHotkey: 'Alt+Q', pinHotkey: 'Alt+W', recordingHotkey: 'Alt+R', pinClickThroughHotkey: '',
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
    for (const key of ['policyProcess', 'policyBuiltIn', 'policyPausedApps', 'policyWpsHint', 'policyLockedHint'])
      assert.equal(row.props.t(key), strings[key])
    assert.ok(!Object.hasOwn(strings, 'wpsCaptureLabel'))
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

test('language selector uses the same keyboard and filtering behavior as the program picker', () => {
  const react = {}
  const page = settingsPage(null, react)
  const root = page({ configForm: { getSnapshot: () => ({ value: { uiLanguage: 'en-US' }, writable: true }) } })
  const row = root.children.find(n => n?.props?.className?.includes('dsh-screenkit-languageCard')).children[0]
  const chosen = []
  const key = (key, isComposing = false) => ({ key, nativeEvent: { isComposing }, preventDefault() {}, stopPropagation() {} })
  let placement = 'above'
  react.stateFor = () => [placement, v => { placement = v }]
  const picker = row.type({ ...row.props, onChange: value => chosen.push(value) }).children[1]
  const menu = picker.children[1]
  assert.equal(menu.type.name, 'SearchableSelect')
  assert.equal(menu.props.above, true)
  const values = []
  let i
  react.stateFor = initial => {
    const index = i++
    if (!(index in values)) values[index] = initial
    return [values[index], v => { values[index] = v }]
  }
  const render = (query) => {
    if (query !== undefined) render().input.onChange({ target: { value: query } })
    i = 0
    const [input, list] = menu.type(menu.props).children
    assert.equal(input.props['aria-controls'], list.props.id)
    return { input: input.props, options: list.children[0] }
  }
  let result = render('')
  assert.equal(result.options.length, 67)
  result.input.onKeyDown(key('ArrowUp'))
  assert.equal(render().input['aria-activedescendant'], result.options.at(-1).props.id)
  render().input.onKeyDown(key('ArrowDown'))
  assert.equal(render().input['aria-activedescendant'], result.options[0].props.id)
  result = render('no-such-code')
  assert.equal(result.options.length, 0)
  assert.equal(result.input['aria-activedescendant'], undefined)
  result.input.onKeyDown(key('Enter'))
  assert.equal(render('  ZH_tw  ').options[0].props.key, 'zh-TW')
  result = render('ko')
  assert.equal(result.options[0].props.key, 'ko-KR')
  result.input.onKeyDown(key('Enter', true))
  picker.props.onKeyDown(key('Escape', true))
  assert.equal(placement, 'above')
  assert.deepEqual(chosen, [])
  picker.props.onKeyDown(key('Escape'))
  assert.equal(placement, null)
  assert.deepEqual(chosen, [])
  result.input.onKeyDown(key('Enter'))
  assert.deepEqual(chosen, ['ko-KR'])
})
