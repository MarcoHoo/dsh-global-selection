// These are limits and allowed values only. Device-specific state stays in
// selection-rules.json and the native reader is authoritative for membership.
export const CAPTURE_MODES = Object.freeze(['safe', 'balanced', 'compatible'])
export const CAPTURE_RULES = Object.freeze(['auto', 'manual', 'off'])
export const DEFAULT_CAPTURE_MODE = 'compatible'
export const DEFAULT_PROTECTION = true
export const WPS_GROUP = ':wps'
export const MAX_RULES = 256
export const MAX_PROCESS_NAME = 240
export const MAX_PROGRAM_INPUT = MAX_PROCESS_NAME + '.exe'.length
