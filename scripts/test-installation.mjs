// Executed inside a freshly extracted ZIP. Never launch the real desktop helper.
import assert from 'node:assert/strict'
import { existsSync, readFileSync } from 'node:fs'
import { createRequire } from 'node:module'
import { fileURLToPath } from 'node:url'
import vm from 'node:vm'
import { name, Config, apply } from 'dsh-screenkit'
import { DEFAULTS } from '../config/settings.js'

const read = file => readFileSync(new URL('../' + file, import.meta.url), 'utf8')
const pkg = JSON.parse(read('package.json'))
const require = createRequire(import.meta.url)
assert.equal(name, pkg.name)
assert.equal(typeof apply, 'function')
assert.equal(Config({}).hotkey.get(), 'Alt+A')
assert.equal(Config({ targetLanguage: 'ko' }).targetLanguage.get(), 'ko')
assert.equal(Object.keys(Config({})).length, Object.keys(DEFAULTS).length)
assert.ok(!existsSync(new URL('../node_modules/esbuild', import.meta.url)))
const modules = fileURLToPath(new URL('../node_modules/', import.meta.url))
for (const specifier of Object.keys(pkg.dependencies))
  assert.ok(require.resolve(specifier).startsWith(modules), 'Dependency must resolve inside archive ' + specifier)

let settings
const events = { addEventListener() {}, removeEventListener() {} }
const load = ({ id, factory }) => {
  assert.equal(id, name)
  settings = factory(specifier => {
    assert.equal(specifier, 'react')
    return {}
  })
}
vm.runInNewContext(read(pkg.exports['./client']), {
  document: events, window: { ...events, __ModuleLoader__: { load } }, AbortController,
}, { timeout: 5000 })
assert.equal(typeof settings.apply, 'function')
console.log('PASS offline host, default settings, client factory and runtime dependencies')
