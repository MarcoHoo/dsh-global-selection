// DSH evaluates a single script and supplies React through its own require.
// Keep the bundle, language catalog and native settings reproducible across
// LF/CRLF checkouts. --check never changes the working tree.
import { build } from 'esbuild'
import { existsSync, mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { languageData } from './language-data.mjs'
import { versionFiles } from './release-info.mjs'
import { nativeSettings } from './native-settings.mjs'

const root = fileURLToPath(new URL('../', import.meta.url))
const read = file => readFileSync(join(root, file), 'utf8').replaceAll('\r\n', '\n')
const check = process.argv.includes('--check')
const pkg = JSON.parse(read('package.json'))
const { name } = pkg
const modules = readdirSync(join(root, 'client'), { recursive: true })
  .filter(file => file.endsWith('.js')).map(file => file.replaceAll('\\', '/')).sort()
const languages = languageData(read, modules.map(file => read('client/' + file)).join('\n'))

const bundle = await build({
  absWorkingDir: root,
  entryPoints: ['client/entry.js'],
  write: false,
  bundle: true,
  platform: 'browser',
  format: 'iife',
  globalName: 'screenkit',
  external: ['react'],
  charset: 'utf8',
  target: 'es2022',
  metafile: true,
  banner: {
    js: '// Generated from client/, config/ and i18n/ by npm run build. Do not edit.\n' +
      'window.__ModuleLoader__.load({\n  id: ' + JSON.stringify(name) + ',\n  factory(require) {',
  },
  footer: { js: '    return screenkit.plugin\n  },\n})' },
  plugins: [{
    name: 'screenkit-assets',
    setup(context) {
      context.onResolve({ filter: /^screenkit:messages$/ }, () => ({ path: 'messages', namespace: 'generated' }))
      context.onLoad({ filter: /.*/, namespace: 'generated' }, () => ({
        loader: 'json', contents: JSON.stringify(languages.client),
      }))
      context.onLoad({ filter: /\.css$/ }, ({ path }) => ({
        loader: 'text', contents: readFileSync(path, 'utf8').replaceAll('\r\n', '\n'),
      }))
    },
  }],
})

const [output] = Object.values(bundle.metafile.outputs)
if (bundle.outputFiles.length !== 1 || output.imports.some(item => item.path !== 'react')) {
  throw new Error('Expected one settings script with only host-provided React')
}

const generated = new Map([
  ...versionFiles(read, pkg, existsSync(join(root, 'package-lock.json'))),
  ['client.js', bundle.outputFiles[0].text],
  ['native/target-languages.json', languages.native],
  ['native/src/Generated/Settings.g.cs', nativeSettings()],
])
const stale = []
for (const [file, contents] of generated) {
  const path = join(root, file)
  if (existsSync(path) && read(file) === contents) continue
  stale.push(file)
  if (check) continue
  mkdirSync(dirname(path), { recursive: true })
  writeFileSync(path, contents)
}
if (check && stale.length) throw new Error('Run npm run build to refresh ' + stale.join(', '))
console.log(languages.count + ' languages, ' + languages.strings + ' settings strings each')
console.log(stale.length ? 'Updated ' + stale.join(', ') : 'Generated files are current')
