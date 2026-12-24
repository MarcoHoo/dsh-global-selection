import assert from 'node:assert/strict'
import { existsSync, readFileSync } from 'node:fs'
import { test } from 'node:test'
import { PACKAGE_VERSION } from '../host/config.js'
import { releaseInfo, syncGuide, syncLock } from '../scripts/release-info.mjs'
import { pathToFileURL } from 'node:url'

const manifest = JSON.parse(readFileSync(new URL('../package.json', import.meta.url), 'utf8'))
const lock = new URL('../package-lock.json', import.meta.url)

test('release metadata, helper protocol and download links share the package version', () => {
  const version = manifest.version
  const read = path => readFileSync(new URL('../' + path, import.meta.url), 'utf8')
  if (existsSync(lock)) {
    const metadata = JSON.parse(read('package-lock.json'))
    assert.equal(metadata.version, version)
    assert.equal(metadata.packages[''].version, version)
  }
  const info = releaseInfo(manifest)
  assert.equal(PACKAGE_VERSION, version)
  assert.ok(read('native/src/IPC/HostBridge.cs').includes('const string Version = PluginIdentity.Version'))
  const assembly = read('native/src/Generated/Version.g.cs')
  assert.ok(assembly.includes(`const string Version = "${version}"`))
  for (const key of ['AssemblyVersion', 'AssemblyFileVersion'])
    assert.ok(assembly.includes(`${key}("${info.assembly}")`), key)
  assert.ok(read('native/app.manifest').includes(`assemblyIdentity version="${info.assembly}"`))
  for (const file of ['README.md', 'README.zh.md']) {
    const guide = read(file)
    assert.ok(guide.includes('](' + info.url + ')'), file)
    assert.equal(syncGuide(guide, manifest), guide)
    const changed = { ...manifest, version: '98.76.54' }
    const updated = syncGuide(guide, changed)
    assert.ok(updated.includes('**v98.76.54**') && updated.includes(releaseInfo(changed).url))
    assert.throws(() => syncGuide(guide.replace(info.url, 'missing'), manifest))
  }
  if (existsSync(lock)) {
    const updated = JSON.parse(syncLock(read('package-lock.json'), { ...manifest, version: '98.76.54' }))
    assert.equal(updated.version, '98.76.54')
    assert.equal(updated.packages[''].version, '98.76.54')
  }
})

test('DSH versions in the bundle, lockfile and installation guides agree', () => {
  const range = manifest.engines.dsh
  assert.equal(range, '^0.3.0-rc.2 || ^0.4.0-alpha.1')
  // npm omits the lockfile from published packages.
  if (existsSync(lock)) {
    assert.equal(JSON.parse(readFileSync(lock, 'utf8')).packages[''].engines.dsh, range)
  }
  for (const guide of ['README.md', 'README.zh.md']) {
    assert.ok(readFileSync(new URL('../' + guide, import.meta.url), 'utf8').includes(range), guide)
  }
})

// Point this at a local @deepseek-ai/dsh-app-boot/lib/index.js when testing a
// desktop release. Use the host's actual prerelease rules without bundling DSH.
if (process.env.DSH_TEST_APP_BOOT) {
  test('DSH accepts supported builds without exemptions and rejects adjacent unsupported builds', async () => {
    const { evaluatePluginCompatibility } = await import(pathToFileURL(process.env.DSH_TEST_APP_BOOT).href)
    const supported = ['0.3.0-rc.2', '0.3.0-rc.4', '0.3.0', '0.3.2', '0.4.0-alpha.1', '0.4.0-rc.1', '0.4.0', '0.4.1']
    const unsupported = ['0.2.9', '0.3.0-rc.1', '0.4.0-alpha.0', '0.5.0-alpha.1', '0.5.0', '1.0.0']
    for (const version of supported) {
      assert.equal(evaluatePluginCompatibility(manifest, {}, version), undefined, version)
    }
    for (const version of unsupported) {
      const issue = evaluatePluginCompatibility(manifest, {}, version)
      assert.equal(issue?.requirements['engines.dsh'], manifest.engines.dsh, version)
      assert.equal(issue.exempted, false, version)
    }
  })
}
