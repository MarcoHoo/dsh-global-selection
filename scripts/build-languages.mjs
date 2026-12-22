// DSH loads client.js as a single script. Inline only the settings strings.
// The standalone Windows helper embeds the same source dictionaries at build time.
import { readFileSync, writeFileSync } from 'node:fs'
import { LANGUAGE_SEARCH_ALIASES, LEGACY_TARGETS, UI_LANGUAGES } from '../languages.js'

const root = new URL('../', import.meta.url)
const read = file => readFileSync(new URL(file, root), 'utf8')
const client = read('client.js')
const eol = client.includes('\r\n') ? '\r\n' : '\n'
const start = '    // BEGIN GENERATED LANGUAGES'
const end = '    // END GENERATED LANGUAGES'
const first = client.indexOf(start)
const last = client.indexOf(end)
if (first < 0 || last < first) throw new Error('Missing language markers in client.js')
const source = client.slice(0, first) + client.slice(last)
const settings = new Set(Array.from(source.matchAll(/\b(?:t|setError)\('([a-zA-Z0-9]+)'\)|\berror: '([a-zA-Z0-9]+)'/g),
  match => match[1] || match[2]))
const definitions = read('languages.js').replaceAll('export ', '').trimEnd()
  .split(/\r?\n/).map(line => line ? '    ' + line : '')

const lines = [start, ...definitions, '    const MESSAGES = {']
// The WPF picker reads native names and aliases without loading 66 dictionaries.
const catalog = JSON.stringify({ names: UI_LANGUAGES, aliases: LEGACY_TARGETS, search: LANGUAGE_SEARCH_ALIASES }, null, 2) + '\n'
const nativeFile = 'native/target-languages.json'
if (process.argv.includes('--check')) {
  if (read(nativeFile).replaceAll('\r\n', '\n') !== catalog) throw new Error('Run npm run build:languages to refresh ' + nativeFile)
} else {
  writeFileSync(new URL(nativeFile, root), catalog)
}
for (const code of Object.keys(UI_LANGUAGES)) settings.add('target.' + code)
const base = JSON.parse(read('i18n/en-US.json'))
for (const locale of Object.keys(UI_LANGUAGES)) {
  const data = JSON.parse(read('i18n/' + locale + '.json'))
  for (const key of new Set([...Object.keys(base), ...Object.keys(data), ...settings])) {
    if (!Object.hasOwn(base, key) || typeof data[key] !== 'string' || !data[key].trim()) {
      throw new Error('Invalid or missing string ' + locale + '/' + key)
    }
  }
  const subset = Object.fromEntries(Array.from(settings, key => [key, data[key]]))
  lines.push('      ' + JSON.stringify(locale) + ': ' + JSON.stringify(subset) + ',')
}
// Keep the settings and the native toolbar on the same quality labels.
const recording = JSON.parse(read('native/assets/recording.json'))
lines.push('    }', '    const RECORDING_SETTINGS = {')
for (const code of Object.keys(UI_LANGUAGES)) {
  const common = JSON.parse(read('i18n/' + code + '.json'))
  const { settingsTitle, saveDirLabel, saveDirHint = '%LOCALAPPDATA%\\dsh-screenkit\\Recordings  ·  Enter → ' + common.save } = recording[code]
  for (const key of ['shot', 'record', 'start', 'pause', 'resume', 'system', 'mic', 'choose', 'gifSilent', 'quality', 'saved', 'ready', 'tray', 'play', 'recover', 'cleanup']) {
    if (!recording[code][key]?.trim()) throw new Error('Missing recording control ' + code + '/' + key)
  }
  const { hotkeyLabel, hotkeyHint, qualityLabel, sd: standard = 'SD', hd: high = 'HD', native: original = '1:1',
    qualityHint = 'MP4 (' + original + ') → GIF (' + high + ')' } = recording[code]
  if (!settingsTitle || !saveDirLabel || !saveDirHint || !qualityLabel || !hotkeyLabel || !hotkeyHint) throw new Error('Missing recording settings for ' + code)
  const fields = { settingsTitle, hotkeyLabel, hotkeyHint, saveDirLabel, saveDirHint, qualityLabel, qualityHint, standard, high, original }
  lines.push('      ' + JSON.stringify(code) + ': ' + JSON.stringify(fields) + ',')
}
lines.push('    }', end)
const updated = client.slice(0, first) + lines.join(eol) + client.slice(last + end.length)
if (updated !== client) {
  if (process.argv.includes('--check')) throw new Error('Run npm run build:languages to refresh client.js')
  writeFileSync(new URL('client.js', root), updated)
}
console.log(Object.keys(UI_LANGUAGES).length + ' languages, ' + settings.size + ' settings strings each')
