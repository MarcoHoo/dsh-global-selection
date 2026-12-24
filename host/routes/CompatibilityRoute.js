// Owner-only Connection route. Device rules live with the native reader.
import { randomUUID } from 'node:crypto'
import { CAPTURE_MODES, CAPTURE_RULES, MAX_PROGRAM_INPUT, WPS_GROUP } from '../../config/capture-policy.js'

const modes = new Set(CAPTURE_MODES)
const rules = new Set(CAPTURE_RULES)
const revisionId = value => typeof value === 'string' && /^[a-f0-9]{32}$/.test(value)
const appName = value => typeof value === 'string' && value.length <= MAX_PROGRAM_INPUT &&
  !/[<>:"/\\|?*\x00-\x1f\x7f]/.test(value) && !!value.trim().replace(/\.exe$/i, '').trim()
const editableGroups = new Set([WPS_GROUP])
const ruleTarget = value => editableGroups.has(value) || appName(value)
function readCatalog(entries) {
  if (!Array.isArray(entries)) return
  const result = []
  for (const entry of entries) {
    if (!entry || typeof entry.key !== 'string' || !/^:[a-z][a-z0-9-]{0,63}$/.test(entry.key) ||
        result.some(group => group.key === entry.key) || entry.locked !== !editableGroups.has(entry.key) ||
        typeof entry.label !== 'string' || !entry.label.trim() ||
        !Array.isArray(entry.members) || !entry.members.length || !entry.members.every(appName)) return
    const { key, label, locked, members } = entry
    result.push({ key, label, locked, members })
  }
  if (result.filter(group => !group.locked).length !== editableGroups.size) return
  return result
}
const reply = (data, status = 200) => Response.json(data, { status, headers: { 'cache-control': 'no-store' } })

async function command(request) {
  if (request.method === 'GET') return { action: 'read' }
  if (request.method !== 'POST' || request.headers.get('content-type')?.split(';')[0].trim() !== 'application/json') return
  const raw = await request.text()
  if (raw.length > 2048) return
  const { action, revision, app, value } = JSON.parse(raw)
  // The process list is a user-initiated, read-only request. Never include it
  // in the periodically refreshed settings or a rule-write response.
  if (action === 'listPrograms') return { action }
  if (!revisionId(revision)) return
  if ((action === 'protect' && ['true', 'false'].includes(value)) ||
      (action === 'mode' && modes.has(value))) return { action, revision, value }
  if (action === 'reset') return { action, revision }
  if (action === 'resume' ? !appName(app) : !ruleTarget(app)) return
  if (action === 'remove' || action === 'resume') return { action, revision, app }
  if (action === 'set' && rules.has(value)) return { action, revision, app, value }
}

export function createPolicyChannel(send) {
  const pending = new Map()
  async function handle(request) {
    const fields = await command(request).catch(() => null)
    if (!fields || request.signal.aborted) return reply({ error: 'invalid' }, 400)
    if (pending.size >= 8) return reply(null, 429)
    const requestId = randomUUID()
    return new Promise(resolve => {
      const cancel = () => finish(null, 503)
      const timer = setTimeout(cancel, 3500)
      function finish(data, status) {
        clearTimeout(timer)
        pending.delete(requestId)
        request.signal.removeEventListener('abort', cancel)
        resolve(reply(data, status))
      }
      pending.set(requestId, { action: fields.action, finish })
      request.signal.addEventListener('abort', cancel, { once: true })
      if (!send({ type: 'selection-policy', requestId, ...fields })) cancel()
    })
  }

  return {
    route: { path: '/api/dsh-screenkit.compatibility', methods: ['GET', 'POST'], requestBody: 'buffered', fetch: handle },
    receive({ requestId, state, error, programs }) {
      const request = pending.get(requestId)
      if (!request) return
      const { action, finish } = request
      if (action === 'listPrograms') {
        if (!Array.isArray(programs) || !programs.every(name => appName(name) && /\.exe$/i.test(name))) {
          return finish(null, 503)
        }
        return finish({ programs }, 200)
      }
      if (!state || !revisionId(state.revision) || !modes.has(state.mode) ||
          typeof state.protect !== 'boolean' || typeof state.storageError !== 'boolean' ||
          !Array.isArray(state.paused) || !state.paused.every(appName) || !state.rules ||
          typeof state.rules !== 'object' || Array.isArray(state.rules) ||
          !Object.entries(state.rules).every(([app, rule]) => ruleTarget(app) && rules.has(rule))) return
      const catalog = readCatalog(state.catalog)
      if (!catalog) return finish(null, 503)
      const { revision, mode, protect, storageError, paused, rules: overrides } = state
      const status = !error ? 200 : error === 'changed' ? 409 : error === 'invalid' ? 400 : 500
      finish({ state: { revision, mode, protect, storageError, paused, rules: overrides, catalog },
        error: ['changed', 'invalid', 'storage'].includes(error) ? error : null }, status)
    },
    reset() {
      for (const { finish } of pending.values()) finish(null, 503)
    },
  }
}
