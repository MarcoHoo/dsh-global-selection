import { version } from '../../package.json'
import { PROTOCOL } from '../../config/protocol.js'
import { useEffect, useRef, useState } from '../react.js'
import { HOTKEY_FIELDS, HOTKEY_MAX_LENGTH, SETTINGS } from '../../config/settings.js'
import { hotkeyEnabled } from '../hotkeys.js'
import { hotkeyRequest } from '../services/hotkeyApi.js'

const dependencies = [...new Set(HOTKEY_FIELDS.map(key => SETTINGS[key].enabledBy)), ...HOTKEY_FIELDS]

export function useHotkeys(settings, visible) {
  const [state, setState] = useState(null)
  const [busy, setBusy] = useState(false)
  const refresh = useRef(null)
  const signature = JSON.stringify(dependencies.map(k => settings[k]))
  useEffect(() => {
    if (!visible) return
    let timer, current
    let disposed = false
    let missed = 0
    const load = async field => {
      if (disposed || (!field && (current || document.hidden))) return
      clearTimeout(timer)
      current?.abort()
      const controller = new AbortController()
      current = controller
      if (field) setBusy(true)
      const timeout = setTimeout(() => controller.abort(), 4000)
      try {
        const data = await hotkeyRequest(field ? { action: 'retry', field } : null, controller.signal)
        if (disposed || current !== controller) return
        if (data?.error === 'helper-stopped' || data?.error === 'helper-incompatible') {
          missed = 0
          setState({ signature, items: null, stopped: data.error === 'helper-stopped', update: data.error === 'helper-incompatible' })
          return
        }
        const items = Object.fromEntries(data.items.map(item => [item.field, item]))
        if (!HOTKEY_FIELDS.every(k => items[k]?.configured === settings[k].trim().slice(0, HOTKEY_MAX_LENGTH) &&
            (items[k].status === 'disabled') === !hotkeyEnabled(settings, k))) throw new Error('Waiting for current config')
        missed = 0
        setState(previous => ({ signature, items, update: field ? previous?.update :
          data.bridge?.protocol !== PROTOCOL || data.bridge?.version !== version || data.bridge?.update }))
      } catch {
        if (disposed || current !== controller) return
        if (++missed >= 3 || field) setState({ signature, items: null })
      } finally {
        clearTimeout(timeout)
        if (!disposed && current === controller) {
          current = null
          setBusy(false)
          // Read the host cache only. This never unregisters or probes a
          // working chord, even after another window changes the settings.
          if (!document.hidden) timer = setTimeout(() => load(), missed && missed < 3 ? 240 : 3500)
        }
      }
    }
    const onFocus = () => { if (!document.hidden) void load() }
    refresh.current = load
    setBusy(false)
    onFocus()
    window.addEventListener('focus', onFocus)
    document.addEventListener('visibilitychange', onFocus)
    return () => {
      disposed = true
      refresh.current = null
      clearTimeout(timer)
      current?.abort()
      window.removeEventListener('focus', onFocus)
      document.removeEventListener('visibilitychange', onFocus)
    }
  }, [signature, visible])
  const items = state?.signature === signature ? state.items : undefined
  return { items: items || {}, offline: items === null, stopped: items === null && state?.stopped,
    update: state?.signature === signature && state.update, busy, retry: field => refresh.current?.(field) }
}
