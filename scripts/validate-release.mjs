import { execSync } from 'node:child_process'
import { createHash } from 'node:crypto'
import { lstatSync, readFileSync, readdirSync, realpathSync, writeFileSync } from 'node:fs'
import { dirname, join, posix, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { releaseInfo, versionFiles } from './release-info.mjs'

const root = dirname(fileURLToPath(new URL('../package.json', import.meta.url)))
const read = file => readFileSync(join(root, file), 'utf8').replaceAll('\r\n', '\n')
const pkg = JSON.parse(read('package.json'))
const lock = JSON.parse(read('package-lock.json'))
const binaries = ['native/dsh-screenkit.exe', 'native/dsh-screenkit.exe.config']
const required = [
  ...binaries, 'package.json', 'package-lock.json', 'LICENSE', 'README.md', 'README.zh.md',
  'index.js', 'client.js', 'config/settings.js', 'config/protocol.js', 'host/plugin.js',
  'host/native/HelperTransport.js', 'host/translation/TranslationService.js', 'cordis.patch.yml',
  'client/entry.js', 'languages.js', 'logic.js', 'icon.ico', 'icon.svg',
  'native/build.ps1', 'native/app.manifest', 'native/app.config', 'native/target-languages.json',
  'native/src/Generated/Settings.g.cs', 'native/src/Generated/Version.g.cs', 'native/src/App/Program.cs',
  'native/assets/recording.json', 'scripts/build-client.mjs', 'scripts/release.ps1',
  'docs/ARCHITECTURE.md', 'docs/PROTOCOL.md', 'docs/TESTING.md', 'docs/RELEASE.md',
]
const roots = new Set(['index.js', 'logic.js', 'client.js', 'languages.js', 'LICENSE', 'README.md', 'README.zh.md',
  'icon.svg', 'icon.ico', 'package.json', 'package-lock.json', 'CHANGELOG.md', 'cordis.patch.yml',
  'native/app.config', 'native/app.manifest', 'native/README.md', 'native/target-languages.json', 'native/build.ps1',
  ...binaries])
const permitted = [
  /^(?:client|config|host)\/[A-Za-z0-9_./-]+\.(?:js|css)$/,
  /^(?:locale|i18n)\/[\w-]+\.json$/,
  /^native\/src\/[\w./-]+\.cs$/,
  /^native\/assets\/(?:app-256\.png|app\.ico|recording\.json)$/,
  /^scripts\/[\w.-]+\.(?:mjs|ps1)$/,
  /^test\/[\w./-]+\.(?:cs|mjs)$/,
  /^docs\/(?:[\w-]+\.md|(?:screenshots|support)\/[\w.-]+\.(?:png|jpg))$/,
]
const runtime = Object.entries(lock.packages).filter(([name, info]) => name && !info.dev)
const runtimePaths = new Set(runtime.map(([name]) => name))
const productionFile = /^(?:package\.json|README\.md|LICENSE|(?:lib|dist|src)\/[\w./-]+\.(?:[cm]?js|[cm]?ts|map))$/

function check(condition, message) {
  if (!condition) throw new Error(message)
}

export function checkPath(name) {
  check(/^[a-z0-9_@./-]+$/i.test(name) &&
    !name.split('/').some(part => !part || part.startsWith('.') || part.endsWith('.') ||
      /^(?:con|prn|aux|nul|com\d|lpt\d)(?:\.|$)/i.test(part)), 'Unsafe package path ' + name)
  if (roots.has(name) || permitted.some(re => re.test(name))) return
  for (const dir of runtimePaths) {
    if (name.startsWith(dir + '/') && productionFile.test(name.slice(dir.length + 1)) &&
        !name.slice(dir.length + 1).includes('node_modules/')) return
  }
  throw new Error('Unexpected package file ' + name)
}

function walk(directory) {
  const files = []
  for (const entry of readdirSync(join(root, directory), { withFileTypes: true })) {
    const name = directory + '/' + entry.name
    check(!entry.isSymbolicLink(), 'A release cannot include a link ' + name)
    if (entry.isDirectory()) {
      if (entry.name !== 'node_modules') files.push(...walk(name))
    } else if (entry.isFile()) files.push(name)
  }
  return files
}

export function checkContents(files) {
  const names = new Set()
  const folded = new Set()
  for (const file of files) {
    checkPath(file)
    check(!folded.has(file.toLowerCase()), 'Duplicate Windows path ' + file)
    folded.add(file.toLowerCase())
    names.add(file)
  }
  for (const file of required) check(names.has(file), 'Missing release file ' + file)
  for (const dir of ['client', 'config', 'host', 'native/src', 'native/assets', 'test', 'scripts', 'i18n', 'locale'])
    for (const file of walk(dir)) check(names.has(file), 'Source omitted from release ' + file)
  check(files.filter(f => f.startsWith('i18n/')).length === 66, 'Expected all interface languages')
  for (const [dir, dep] of runtime) {
    const file = dir + '/package.json'
    check(names.has(file) && JSON.parse(read(file)).version === dep.version, 'Missing or stale runtime package ' + dir)
    for (const item of walk(dir)) check(names.has(item), 'Missing runtime file ' + item)
  }
  for (const file of files.filter(f => f.endsWith('.md') && !f.startsWith('node_modules/'))) {
    for (const [, href] of read(file).matchAll(/\]\(([^)\s]+)\)/g)) {
      if (/^(?:https?:|mailto:|#)/i.test(href)) continue
      const target = posix.join(posix.dirname(file), decodeURIComponent(href.split('#')[0]))
      check(names.has(target), 'Broken package link ' + file + ' -> ' + href)
    }
  }
}

export function releasePlan() {
  const metadata = releaseInfo(pkg)
  for (const [file, expected] of versionFiles(read, pkg)) check(read(file) === expected, 'Version mismatch ' + file)
  check(pkg.engines.dsh === lock.packages[''].engines.dsh, 'Lockfile DSH engine range does not match')
  const [result] = JSON.parse(execSync('npm pack --dry-run --json --ignore-scripts --silent', {
    cwd: root, encoding: 'utf8', windowsHide: true, maxBuffer: 8 * 1024 * 1024,
  }))
  const names = result.files.map(file => file.path).filter(name => !binaries.includes(name))
  names.push(...binaries, 'package-lock.json')
  for (const dir of runtimePaths) names.push(...walk(dir))
  checkContents(names)
  const items = names.sort().map(name => {
    if (binaries.includes(name)) return { name, native: true }
    const path = join(root, name)
    check(lstatSync(path).isFile() && realpathSync(path) === join(realpathSync(root), name),
      'File is outside the release source tree ' + name)
    return { name, sha256: createHash('sha256').update(readFileSync(path)).digest('hex') }
  })
  return { ...metadata, name: pkg.name, version: pkg.version, items }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const plan = releasePlan()
  if (process.argv[2] === '--plan') writeFileSync(process.argv[3], JSON.stringify(plan))
  console.log('Checked ' + plan.items.length + ' files for ' + plan.zip)
}
