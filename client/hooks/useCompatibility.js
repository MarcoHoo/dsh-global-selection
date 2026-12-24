import { useCallback, useEffect, useRef, useState } from '../react.js'
import { compatibilityRequest } from '../services/compatibilityApi.js'

export function useCompatibility(open, disabled) {
  const [state, setState] = useState(null)
  const [busy, setBusy] = useState(false)
  const [error, setErrorCode] = useState('')
  const [confirm, setConfirm] = useState(false)
  const pending = useRef(null)
  const request = useCallback(async body => {
    if (pending.current) {
      if (!body || pending.current.write) return false
      pending.current.abort()
    }
    const controller = new AbortController()
    controller.write = !!body
    pending.current = controller
    if (body) {
      setBusy(true)
      setErrorCode('')
      setConfirm(false)
    }
    try {
      const { ok, data } = await compatibilityRequest(body, controller.signal)
      if (controller.signal.aborted) return false
      // An already running host may still serve the previous settings protocol.
      if (data?.state && !Array.isArray(data.state.catalog)) {
        setState(null)
        setErrorCode('offline')
        return false
      }
      if (data?.state) setState(previous => ({
        ...data.state, programsAvailable: data.bridge?.programs ?? previous?.programsAvailable ?? true,
      }))
      if (!ok || !data?.state) {
        setErrorCode(data?.error === 'helper-incompatible' ? 'incompatible' : data?.error || 'offline')
        return false
      }
      setErrorCode(previous => body || previous === 'offline' || previous === 'incompatible' ? '' : previous)
      return true
    } catch {
      if (!controller.signal.aborted) setErrorCode('offline')
      return false
    } finally {
      if (pending.current === controller) {
        pending.current = null
        if (body) setBusy(false)
      }
    }
  }, [])
  useEffect(() => {
    if (!open) return
    void request()
    const timer = setInterval(() => { if (!document.hidden) void request() }, 5000)
    return () => {
      clearInterval(timer)
      if (!pending.current?.write) pending.current?.abort()
    }
  }, [open, request])
  useEffect(() => () => pending.current?.abort(), [])

  const locked = disabled || busy || !state || (error === 'offline' || error === 'incompatible')
  const blocked = locked || state?.storageError
  const update = (action, value, app) => !locked && request({ action, revision: state.revision, value, app })
  return { state, busy, error, locked, blocked, request, update, confirm, setConfirm }
}
