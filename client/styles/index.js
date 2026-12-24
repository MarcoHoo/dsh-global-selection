import base from './base.css'
import controls from './controls.css'
import hotkeys from './hotkeys.css'
import fields from './fields.css'
import compatibility from './compatibility.css'
import advanced from './advanced.css'
import dialogs from './dialogs.css'
import layout from './layout.css'
import search from './search.css'

// Keep the cascade and the inline style tag used by DSH.
export const CSS = '\n' + [base, controls, hotkeys, fields, compatibility, advanced, dialogs, layout, search].join('')
