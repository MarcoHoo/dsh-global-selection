// Shared, serializable settings contract. Only native:true fields may cross the
// helper boundary. Local app rules have their own store and never enter DSH.
import { UI_LANGUAGES, normalizeTargetLanguage, resolveUiLanguage } from '../languages.js'

export const TARGET_LANGUAGES = Object.freeze(['auto', ...Object.keys(UI_LANGUAGES)])
export const HOTKEY_MAX_LENGTH = 80
// Ordered from shortest to longest for the settings menu. The helper uses
// zero to skip automatic deletion entirely.
export const PIN_HISTORY_DAYS = Object.freeze({ '1d': 1, '3d': 3, '7d': 7, '1m': 30, forever: 0 })
const toggle = { type: 'boolean', default: true, native: true }
const shortcut = (chord, order, enabledBy = 'screenshotEnabled') => ({
  type: 'string', default: chord, native: true, enabledBy, order, maxLength: HOTKEY_MAX_LENGTH,
})

export const SETTINGS = {
  uiLanguage: { type: 'enum', values: TARGET_LANGUAGES, default: 'auto', native: true },
  enabled: toggle,
  autoCapture: toggle,
  toolbarTimeoutSeconds: { type: 'integer', min: 0, max: 3600, default: 10, native: true, inputLength: 8 },
  hotkey: shortcut('Alt+A', 1, 'enabled'),
  targetLanguage: { type: 'enum', values: TARGET_LANGUAGES, default: 'auto', native: true },
  appearance: { type: 'enum', values: ['dark', 'light', 'system'], default: 'dark', native: true },
  showSource: toggle,
  skipDSH: toggle,
  screenshotEnabled: toggle,
  screenshotHotkey: shortcut('Alt+Q', 2),
  screenshotAutoCopy: toggle,
  screenshotStrokeWidth: { type: 'integer', min: 1, max: 24, default: 6, native: true, inputLength: 3 },
  screenshotTextFontSize: { type: 'integer', min: 6, max: 300, default: 30, native: true, inputLength: 3 },
  screenshotTextFontFamily: { type: 'string', default: 'Microsoft YaHei UI', maxLength: 100, nonempty: true, native: true },
  pinSaveDir: { type: 'string', default: '', directory: 'pin-history', maxLength: 500, native: true },
  recordingHotkey: shortcut('Alt+R', 5),
  // The editor limits new input. Never truncate an existing recording path.
  recordingSaveDir: { type: 'string', default: '', directory: 'Recordings', inputLength: 500, native: true },
  recordingQuality: { type: 'enum', values: ['standard', 'high', 'original'], default: 'high', native: true },
  pinHotkey: shortcut('Alt+W', 3),
  pinClickThroughHotkey: shortcut('', 4),
  pinHistoryRetention: { type: 'enum', values: Object.keys(PIN_HISTORY_DAYS), default: '7d', native: true },
  provider: { type: 'string', default: '', maxLength: 160 },
  model: { type: 'string', default: '', maxLength: 200 },
  reasoningEffort: { type: 'string', default: '', maxLength: 40 },
  translatePrompt: { type: 'string', default: '', maxLength: 8000, trim: false },
}

const entries = Object.entries(SETTINGS)
for (const [, spec] of entries) {
  if (spec.values) Object.freeze(spec.values)
  Object.freeze(spec)
}
Object.freeze(SETTINGS)

export const DEFAULTS = Object.freeze(Object.fromEntries(entries.map(([key, spec]) => [key, spec.default])))
// The shortcut editor lists pinning before recording, independent of the host schema order.
export const HOTKEY_FIELDS = Object.freeze(entries.filter(([, spec]) => spec.enabledBy)
  .sort(([, a], [, b]) => a.order - b.order).map(([key]) => key))
export const NATIVE_FIELDS = Object.freeze(entries.filter(([, spec]) => spec.native === true).map(([key]) => key))
export const PIN_HISTORY_RETENTION_VALUES = SETTINGS.pinHistoryRetention.values
export const RECORDING_QUALITY_VALUES = SETTINGS.recordingQuality.values

export function shortensRetention(current, next) {
  const days = PIN_HISTORY_DAYS[next]
  return days > 0 && (PIN_HISTORY_DAYS[current] === 0 || days < PIN_HISTORY_DAYS[current])
}

export function inRange(spec, value) {
  return Number.isInteger(value) && value >= spec.min && value <= spec.max
}

function normalizeValue(key, spec, value, editing) {
  if (key === 'targetLanguage') return normalizeTargetLanguage(value)
  switch (spec.type) {
    case 'boolean': return typeof value === 'boolean' ? value : spec.default
    case 'integer': return inRange(spec, value) ? value : spec.default
    case 'enum': return spec.values.includes(value) ? value : spec.default
    case 'string': {
      if (typeof value !== 'string') return spec.default
      // Preserve raw saved text in the editor, including whitespace in drafts.
      if (editing && !spec.nonempty) return value
      const text = spec.trim === false ? value : value.trim()
      return spec.nonempty && !text ? spec.default : text.slice(0, spec.maxLength)
    }
    default: throw new Error('Invalid setting type for ' + key)
  }
}

export function normalizeConfig(raw, { editing = false } = {}) {
  const input = raw && typeof raw === 'object' ? raw : {}
  const result = {}
  for (const [key, spec] of entries) result[key] = normalizeValue(key, spec, input[key], editing)
  return result
}

export function helperConfig(raw) {
  const config = normalizeConfig(raw)
  const result = {}
  for (const key of NATIVE_FIELDS) result[key] = config[key]
  result.uiLanguage = resolveUiLanguage(result.uiLanguage)
  return result
}
