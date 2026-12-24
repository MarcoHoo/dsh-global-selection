import path from 'node:path'
import z from '@deepseek-ai/schemastery'
import { LEGACY_TARGETS } from '../languages.js'
import { SETTINGS } from './settings.js'

function schemaFor(key, spec) {
  switch (spec.type) {
    case 'boolean': return z.boolean()
    case 'integer': return z.number().min(spec.min).max(spec.max).step(1)
    case 'string': return z.string()
    case 'enum':
      // DSH must accept old values before normalization can migrate them.
      return z.union(key === 'targetLanguage' ? [...spec.values, ...Object.keys(LEGACY_TARGETS)] : [...spec.values])
    default: throw new Error('Invalid setting type for ' + key)
  }
}

export function createConfigSchema(dataRoot) {
  const fields = {}
  for (const [key, spec] of Object.entries(SETTINGS)) {
    const fallback = spec.directory ? path.join(dataRoot, spec.directory) : spec.default
    fields[key] = schemaFor(key, spec).default(fallback).volatile()
  }
  return z.object(fields)
}
