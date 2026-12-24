export async function hotkeyRequest(body, signal) {
  const response = await fetch('api/dsh-screenkit.hotkeys', {
    method: body ? 'POST' : 'GET', cache: 'no-store', signal,
    ...(body && { headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) }),
  })
  if (!body && response.status === 503) {
    const status = await response.json().catch(() => null)
    if (status?.error === 'helper-stopped' || status?.error === 'helper-incompatible') return status
  }
  if (!response.ok) throw new Error('Hotkey service unavailable')
  return response.json()
}
