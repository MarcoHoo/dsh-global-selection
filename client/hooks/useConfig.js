import { useCallback, useState, useSyncExternalStore } from '../react.js'
import { inRange, normalizeConfig, SETTINGS } from '../../config/settings.js'
import { resolveUiLanguage } from '../../languages.js'
import { MESSAGES, SYSTEM_LANGUAGE } from '../i18n.js'

const NO_FORM = { status: 'unavailable', writable: false }

export function useConfig(form) {
  const [error, setError] = useState('')
  const subscribe = useCallback((cb) => (form && typeof form.subscribe === 'function' ? form.subscribe(cb) : () => {}), [form])
  const getSnapshot = useCallback(() => (form && typeof form.getSnapshot === 'function'
    ? form.getSnapshot()
    : NO_FORM), [form])
  const snapshot = useSyncExternalStore(subscribe, getSnapshot, getSnapshot)
  const value = normalizeConfig(snapshot.value, { editing: true })
  const code = resolveUiLanguage(value.uiLanguage, SYSTEM_LANGUAGE)
  const t = useCallback(key => MESSAGES[code]?.[key] ?? MESSAGES['en-US'][key] ?? key, [code])

  const setField = useCallback(async (field, value) => {
    if (!form || snapshot.writable === false) return false
    setError('')
    try {
      const accepted = await form.set(field, value)
      if (!accepted) {
        setError('saveFailed')
        return false
      }
      return true
    } catch {
      setError('saveFailed')
      return false
    }
  }, [form, snapshot.writable])

  const commitInteger = (field, errorKey) => draft => {
    const text = String(draft ?? '').trim()
    const next = /^\d+$/.test(text) ? Number(text) : NaN
    if (inRange(SETTINGS[field], next)) return setField(field, next)
    setError(errorKey)
    return Promise.resolve(false)
  }

  return { snapshot, value, code, t, setField, error, setError, commitInteger, disabled: snapshot.writable === false }
}
