// Program enumeration is an explicit, read-only POST, separate from rule polling.
export async function compatibilityRequest(body, signal) {
  const response = await fetch('api/dsh-screenkit.compatibility', {
    method: body ? 'POST' : 'GET', cache: 'no-store', signal,
    ...(body && { headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) }),
  })
  return { ok: response.ok, data: await response.json() }
}
