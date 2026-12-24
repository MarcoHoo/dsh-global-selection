import assert from 'node:assert/strict'
import { existsSync, readFileSync } from 'node:fs'
import { test } from 'node:test'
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
  assert.ok(read('index.js').includes(`const HELPER_VERSION = '${version}'`))
  assert.ok(read('native/src/HostBridge.cs').includes(`const string Version = "${version}"`))
  const assembly = read('native/src/AssemblyInfo.cs')
  for (const key of ['AssemblyVersion', 'AssemblyFileVersion'])
    assert.ok(assembly.includes(`${key}("${version}.0")`), key)
  assert.ok(read('native/app.manifest').includes(`assemblyIdentity version="${version}.0"`))
  for (const guide of ['README.md', 'README.zh.md'])
    assert.ok(read(guide).includes(`/releases/download/v${version}/dsh-screenkit-v${version}.zip`), guide)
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
