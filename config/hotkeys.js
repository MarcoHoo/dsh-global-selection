// Name, Win32 modifier / virtual key, optional aliases. Modifier order is
// also the display order used when comparing chords in the editor.
export const MODIFIERS = [
  ['Ctrl', 0x02, 'control'], ['Alt', 0x01, 'option'], ['Shift', 0x04],
  ['Win', 0x08, 'windows', 'super', 'meta', 'cmd'],
]
export const FUNCTION_KEYS = 24
export const NAMED_KEYS = [
  ['Space', 0x20], ['Enter', 0x0D, 'return'], ['Tab', 0x09], ['Esc', 0x1B, 'escape'],
  ['Backspace', 0x08], ['Delete', 0x2E, 'del'], ['Insert', 0x2D, 'ins'],
  ['Home', 0x24], ['End', 0x23], ['PageUp', 0x21, 'pgup'], ['PageDown', 0x22, 'pgdn'],
  ['Up', 0x26], ['Down', 0x28], ['Left', 0x25], ['Right', 0x27],
  ['PrintScreen', 0x2C, 'prtsc'], ['Pause', 0x13], ['CapsLock', 0x14],
  ['Minus', 0xBD, '-'], ['Equals', 0xBB, 'plus', '='], ['Comma', 0xBC, ','],
  ['Period', 0xBE, '.'], ['Slash', 0xBF, '/'], ['Backtick', 0xC0, '`'],
  ['Semicolon', 0xBA, ';'], ['Quote', 0xDE, "'"], ['BracketLeft', 0xDB, '['],
  ['BracketRight', 0xDD, ']'], ['Backslash', 0xDC, '\\'],
]
