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

test('all 66 language files are complete and the generated settings script is current', () => {
  assert.equal(locales.length, 66)
  assert.deepEqual(readdirSync(file('i18n')).sort(), locales.map(code => code + '.json').sort())
  execFileSync(process.execPath, [fileURLToPath(file('scripts/build-languages.mjs')), '--check'])
  const english = messages('en-US')
  for (const code of locales) {
    const data = messages(code)
    assert.deepEqual(Object.keys(data).sort(), Object.keys(english).sort(), code)
    for (const key of ['promptHint', 'promptPlaceholder']) assert.ok(data[key].includes('{target}'), code + '/' + key)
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
function settingsPage() {
  let page
  const react = {
    createElement: (type, props, ...children) => ({ type, props, children }),
    useState: value => [value, () => {}], useRef: current => ({ current }),
    useCallback: fn => fn, useEffect() {}, useMemo: fn => fn(),
    useSyncExternalStore: (_, readSnapshot) => readSnapshot(),
  }
  const ctx = {
    effect: f => f(), locale: { register() {} },
    inject: (names, fn) => { if (names.includes('configForms')) fn(ctx) },
    configForms: { get() {}, whileServed: (_, fn) => fn() },
    slots: { inject: (_, fn) => fn(), register: (_, component) => { page = component } },
  }
  const load = entry => entry.factory(() => react).apply(ctx)
  vm.runInNewContext(read('client.js'), { window: { __ModuleLoader__: { load } } })
  return page
}

test('plugin settings follow the selected language independently of DSH', () => {
  const render = settingsPage()
  const writes = []
  for (const uiLanguage of locales) {
    const configForm = {
      getSnapshot: () => ({ value: { uiLanguage, targetLanguage: 'ko' }, writable: true }),
      set: (key, value) => { writes.push([key, value]); return true },
    }
    const root = render({ configForm, t: () => 'Host language' })
    assert.equal(root.props.lang, uiLanguage)
    assert.equal(root.props.dir, ['ar', 'fa', 'ur'].includes(uiLanguage) ? 'rtl' : 'ltr')
    const row = root.children.find(node => node?.props?.className?.includes('dgs-languageCard')).children[0]
    const strings = messages(uiLanguage)
    for (const key of ['heroTitle', 'languageLabel', 'toolbarTimeoutLabel', 'toolbarTimeoutHint', 'toolbarTimeoutInvalid', 'targetLabel', 'screenshotHotkeyLabel', 'pinHistoryShortenMessage']) {
      assert.equal(row.props.t(key), strings[key], uiLanguage + '/' + key)
    }
    const picker = row.type(row.props)
    assert.ok(JSON.stringify(picker).includes(UI_LANGUAGES[uiLanguage]))
    const selection = root.children.find(node => node?.props?.className === 'dgs-group')
    const controls = selection.children.find(node => node?.props?.className?.includes('dgs-selectionCard')).children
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
