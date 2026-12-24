import assert from 'node:assert/strict'
import { test } from 'node:test'
import { checkContents, checkPath, releasePlan } from '../scripts/validate-release.mjs'

test('release paths reject private files, links outside the tree, development packages and Windows aliases', () => {
  for (const path of [
    'native/../history.json', '/index.js', 'native\\dsh-screenkit.exe', 'native/src/CON.cs',
    'native/dsh-screenkit.exe~RF370e5ac9.TMP', 'native/HotkeyTests.exe', '.env', 'client/.private.js',
    'test/credentials.json', 'host/helper.log', 'docs/support/selection-rules.json', 'docs/ideas-and-plan/draft.md',
    'node_modules/esbuild/lib/main.js', 'node_modules/@esbuild/win32-x64/esbuild.exe',
    'node_modules/@deepseek-ai/cosmokit/lib/node_modules/pkg/x.js', 'node_modules/.package-lock.json',
  ]) assert.throws(() => checkPath(path), undefined, path)
})

test('offline release plan includes every production module and detects missing or duplicate files', () => {
  const plan = releasePlan()
  const names = plan.items.map(entry => entry.name)
  assert.ok(plan.items.every(item => item.native || /^[\da-f]{64}$/.test(item.sha256)))
  assert.ok(names.includes('node_modules/@deepseek-ai/schemastery/lib/index.mjs'))
  assert.ok(names.includes('native/src/Screenshot/ScreenshotSession.cs'))
  assert.ok(names.includes('native/src/Translation/History/HistoryWriter.cs'))
  for (const omit of ['host/plugin.js', 'native/dsh-screenkit.exe', 'native/dsh-screenkit.exe.config',
    'node_modules/@standard-schema/spec/dist/index.js', 'docs/screenshots/toolbar.png', 'i18n/zh-CN.json'])
    assert.throws(() => checkContents(names.filter(file => file !== omit)), undefined, omit)
  assert.throws(() => checkContents([...names, 'host/Plugin.js']), /Duplicate Windows path/)
})
