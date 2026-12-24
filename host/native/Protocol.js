import { CAPABILITIES, PROTOCOL } from '../../config/protocol.js'

export function negotiate(ready, version) {
  const protocol = ready.protocol === undefined ? 1 : ready.protocol
  const legacy = protocol === 1
  const blocked = !legacy && protocol !== PROTOCOL
  const advertised = new Set(legacy ? ['hotkeys', 'selection-policy', 'list-programs']
    : Array.isArray(ready.capabilities) && !blocked ? ready.capabilities : [])
  const supports = feature => advertised.has(feature)
  const mismatch = blocked || legacy || ready.version !== version || !CAPABILITIES.every(supports)
  return { blocked, supports, mismatch, protocol }
}

// Keep the response shapes understood by previous settings pages. The small
// bridge descriptor is only needed by the two read-only polling requests.
export function describePeer(route, getPeer, version, feature) {
  return { ...route, async fetch(request) {
    const peer = getPeer()
    if (peer && (peer.blocked || !peer.supports(feature))) {
      return Response.json({ error: 'helper-incompatible' }, { status: 503, headers: { 'cache-control': 'no-store' } })
    }
    const response = await route.fetch(request)
    if (!response.ok || request.method !== 'GET') return response
    const payload = await response.json()
    const bridge = { version, protocol: PROTOCOL, update: !!peer?.mismatch,
      programs: !peer || peer.supports('list-programs') }
    return Response.json({ ...payload, bridge }, { headers: { 'cache-control': 'no-store' } })
  } }
}
