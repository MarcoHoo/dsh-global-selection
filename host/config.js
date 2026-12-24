import { readFileSync } from 'node:fs'
import { homedir } from 'node:os'
import path from 'node:path'
import { DEFAULTS, normalizeConfig } from '../config/settings.js'

export const { name: PACKAGE_NAME, version: PACKAGE_VERSION } =
  JSON.parse(readFileSync(new URL('../package.json', import.meta.url), 'utf8'))

export function dataDirectory() {
  return path.join(process.env.LOCALAPPDATA || path.join(homedir(), 'AppData', 'Local'), PACKAGE_NAME)
}

// DSH volatile fields change in place. Each request holds one immutable snapshot.
export function readSettings(rawConfig) {
  const source = rawConfig !== null && typeof rawConfig === 'object' ? rawConfig : {}
  const plain = {}
  for (const key of Object.keys(DEFAULTS)) {
    const field = source[key]
    plain[key] = field !== null && typeof field === 'object' && typeof field.get === 'function'
      ? field.get()
      : field
  }
  return Object.freeze(normalizeConfig(plain))
}
