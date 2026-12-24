import { HOTKEY_FIELDS, SETTINGS } from '../config/settings.js'
import { MODIFIERS, NAMED_KEYS, FUNCTION_KEYS } from '../config/hotkeys.js'

export const HOTKEY_ERRORS = new Set(['invalid', 'occupied', 'failed', 'duplicate'])
const HOTKEY_MODS = MODIFIERS.map(([name]) => name)
const HOTKEY_NAMES = new Map()
for (const [name, , ...aliases] of [...MODIFIERS, ...NAMED_KEYS]) {
  for (const alias of [name, ...aliases]) HOTKEY_NAMES.set(alias.toLowerCase(), name)
}

const functionKey = key => /^F[1-9]\d?$/i.test(key) && Number(key.slice(1)) <= FUNCTION_KEYS
export function chordName(spec) {
  if (!spec.trim()) return ''
  const mods = new Set()
  let key = ''
  for (const part of spec.split('+')) {
    const raw = part.trim()
    const name = HOTKEY_NAMES.get(raw.toLowerCase()) || (functionKey(raw) || /^[a-z0-9]$/i.test(raw) ? raw.toUpperCase() : '')
    if (!name) return null
    if (HOTKEY_MODS.includes(name)) mods.add(name)
    else if (key) return null
    else key = name
  }
  if (!key || (!mods.size && !functionKey(key))) return null
  return [...HOTKEY_MODS.filter(m => mods.has(m)), key].join('+')
}

export const hotkeyEnabled = (settings, field) => settings[SETTINGS[field].enabledBy]

export function hotkeyProblem(settings, items, field, spec) {
  const chord = chordName(spec)
  if (chord === null) return { status: 'invalid' }
  if (chord && hotkeyEnabled(settings, field)) {
    // Undo can reclaim the key this action still owns, even when a
    // different failed edit is waiting for the same chord.
    if (chordName(items[field]?.active || '') === chord) return null
    for (const other of HOTKEY_FIELDS) {
      if (other === field || !hotkeyEnabled(settings, other)) continue
      const runtime = items[other]
      if (runtime?.status === 'paused') continue
      if (chordName(settings[other]) === chord || chordName(runtime?.active || '') === chord) {
        return { status: 'duplicate', conflictWith: other }
      }
    }
  }
  return null
}

export function eventChord(event) {
  const code = event.code || ''
  const held = { Ctrl: event.ctrlKey, Alt: event.altKey, Shift: event.shiftKey, Win: event.metaKey }
  const mods = HOTKEY_MODS.filter(name => held[name])
  const named = { Equal: 'Equals', Backquote: 'Backtick', Escape: 'Esc', ArrowUp: 'Up', ArrowDown: 'Down',
    ArrowLeft: 'Left', ArrowRight: 'Right', NumpadEnter: 'Enter' }
  let key = named[code] || code
  if (/^Key[A-Z]$/.test(code) || /^Digit[0-9]$/.test(code)) {
    // VKs follow the layout for letters, even on a non-QWERTY keyboard.
    key = /^[a-z]$/i.test(event.key) ? event.key.toUpperCase() : code.slice(-1)
  } else if (!code || code === 'Unidentified') {
    key = event.key === ' ' ? 'Space' : named[event.key] || event.key
  }
  if (!key || /^(?:Alt|Control|Shift|Meta)(?:Left|Right)?$/.test(key)) return ''
  return chordName([...mods, key].join('+'))
}
