import { SETTINGS } from '../config/settings.js'
import { LANGUAGE_SEARCH_ALIASES, LEGACY_TARGETS, UI_LANGUAGES } from '../languages.js'

// Keep the host, React client and standalone helper on the same language list.
export function languageData(read, source) {
  const settings = new Set()
  for (const match of source.matchAll(/\b(?:t|setError)\('([a-zA-Z0-9]+)'\)|\berror: '([a-zA-Z0-9]+)'|\bcommitInteger\('\w+', '(\w+)'\)/g)) {
    settings.add(match[1] || match[2] || match[3])
  }
  for (const code of Object.keys(UI_LANGUAGES)) settings.add('target.' + code)
  const messages = {}
  const recording = JSON.parse(read('native/assets/recording.json'))
  const recordingSettings = {}
  const recordingPath = '%LOCALAPPDATA%\\dsh-screenkit\\' + SETTINGS.recordingSaveDir.directory
  const base = JSON.parse(read('i18n/en-US.json'))
  for (const code of Object.keys(UI_LANGUAGES)) {
    const data = JSON.parse(read('i18n/' + code + '.json'))
    for (const key of new Set([...Object.keys(base), ...Object.keys(data), ...settings])) {
      if (!Object.hasOwn(base, key) || typeof data[key] !== 'string' || !data[key].trim()) {
        throw new Error('Invalid or missing string ' + code + '/' + key)
      }
    }
    const subset = Object.fromEntries(Array.from(settings, key => [key, data[key]]))
    messages[code] = subset

    // Keep the settings and the native toolbar on the same quality labels.
    if (!recording[code]) throw new Error('Missing recording strings for ' + code)
    const { settingsTitle, saveDirLabel, saveDirHint = recordingPath + '  ·  Enter → ' + data.save } = recording[code]
    for (const key of ['shot', 'record', 'start', 'pause', 'resume', 'system', 'mic', 'choose', 'gifSilent', 'quality', 'saved', 'ready', 'tray', 'play', 'recover', 'cleanup']) {
      if (!recording[code][key]?.trim()) throw new Error('Missing recording control ' + code + '/' + key)
    }
    const { hotkeyLabel, hotkeyHint, qualityLabel, sd: standard = 'SD', hd: high = 'HD', native: original = '1:1',
      qualityHint = 'MP4 (' + original + ') → GIF (' + high + ')' } = recording[code]
    if (!settingsTitle || !saveDirLabel || !saveDirHint || !qualityLabel || !hotkeyLabel || !hotkeyHint) throw new Error('Missing recording settings for ' + code)
    const fields = { settingsTitle, hotkeyLabel, hotkeyHint, saveDirLabel, saveDirHint, qualityLabel, qualityHint, standard, high, original }
    recordingSettings[code] = fields
  }

  const catalog = { names: UI_LANGUAGES, aliases: LEGACY_TARGETS, search: LANGUAGE_SEARCH_ALIASES }
  return {
    client: { MESSAGES: messages, RECORDING_SETTINGS: recordingSettings },
    native: JSON.stringify(catalog, null, 2) + '\n',
    count: Object.keys(UI_LANGUAGES).length,
    strings: settings.size,
  }
}
