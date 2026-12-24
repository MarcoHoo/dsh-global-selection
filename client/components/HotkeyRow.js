import { h, useEffect, useRef, useState } from '../react.js'
import { FUNCTION_KEYS } from '../../config/hotkeys.js'
import { HOTKEY_MAX_LENGTH } from '../../config/settings.js'
import { HOTKEY_ERRORS, eventChord } from '../hotkeys.js'
import { hotkeyRequest } from '../services/hotkeyApi.js'
import { desktopShortcuts } from '../services/desktop.js'

function hotkeyStatusText(item, labels, t) {
  switch (item?.status) {
    case 'registered': return t('hotkeyOn')
    case 'disabled': return t('heroOff')
    case 'paused': return t('paused')
    case 'unset': return t('hotkeyUnset')
    case 'occupied': return t('hotkeyOccupied')
    case 'duplicate': return t('hotkeyDuplicate').replace('{0}', labels[item.conflictWith])
    case 'invalid': return t('hotkeyFormat') + ' · Ctrl+Alt+Q / F1–F' + FUNCTION_KEYS
    case 'failed': return t('hotkeyFailed') + (item.errorCode ? ' (' + item.errorCode + ')' : '')
    case 'offline': return t('hotkeyOffline')
    default: return t('hotkeyChecking')
  }
}

export function HotkeyRow({ field, label, hint, value, disabled, runtime, labels, t, validate, onCommit }) {
  const [draft, setDraft] = useState(null)
  const [focused, setFocused] = useState(false)
  const [manual, setManual] = useState(false)
  const [rejected, setRejected] = useState(null)
  const [saving, setSaving] = useState(false)
  const input = useRef(null)
  const draftRef = useRef(null)
  const edit = next => {
    draftRef.current = next
    setDraft(next)
    setRejected(null)
  }
  useEffect(() => { edit(null) }, [value])
  useEffect(() => {
    if (!focused || manual || disabled) return
    let session
    const listen = async () => {
      if (session || document.activeElement !== input.current || !document.hasFocus()) return
      const token = globalThis.crypto?.randomUUID?.() || Date.now() + '-' + Math.random().toString(36).slice(2)
      const controller = new AbortController()
      const { signal } = controller
      const shortcuts = desktopShortcuts
      session = { controller, token, shortcuts }
      // Let DSH temporarily suppress its own native menu accelerators.
      void shortcuts?.recording(true).catch(() => {})
      try {
        while (!signal.aborted && document.activeElement === input.current && document.hasFocus()) {
          const result = await hotkeyRequest({ action: 'listen', token }, signal)
          if (result?.spec && !signal.aborted && document.activeElement === input.current && document.hasFocus()) edit(result.spec)
        }
      } catch { /* DOM keydown and text input still work without the native bridge. */ }
    }
    const end = () => {
      if (!session) return
      const { controller, token, shortcuts } = session
      session = null
      controller.abort()
      void shortcuts?.recording(false).catch(() => {})
      void hotkeyRequest({ action: 'end', token }).catch(() => {})
    }
    void listen()
    window.addEventListener('focus', listen)
    window.addEventListener('blur', end)
    return () => {
      end()
      window.removeEventListener('focus', listen)
      window.removeEventListener('blur', end)
    }
  }, [focused, manual, disabled])

  const commit = async () => {
    const next = draftRef.current?.trim()
    if (next === undefined || disabled || saving) return
    if (value === next) { edit(null); return }
    const problem = validate(next)
    if (problem) {
      edit(null)
      setRejected({ ...problem, spec: next })
      return
    }
    setSaving(true)
    try { await onCommit(next) } finally { setSaving(false); edit(null) }
  }
  const keyDown = event => {
    event.stopPropagation()
    if (event.nativeEvent?.isComposing || event.isComposing) return
    const plain = !event.ctrlKey && !event.altKey && !event.metaKey
    if (plain && event.key === 'Tab') return
    if (plain && !event.shiftKey && (event.key === 'Escape' || event.key === 'Enter')) {
      event.preventDefault()
      if (event.key === 'Escape') edit(null)
      event.currentTarget.blur()
      return
    }
    if (manual) return
    event.preventDefault()
    if (event.repeat) return
    if (plain && !event.shiftKey && (event.key === 'Backspace' || event.key === 'Delete')) {
      edit('')
      return
    }
    const chord = eventChord(event)
    if (chord === null) { edit(null); setRejected({ status: 'invalid' }) }
    else if (chord) edit(chord)
  }
  const current = runtime.items[field] || { status: runtime.offline ? 'offline' : 'checking' }
  const local = rejected || (draft !== null && draft !== value && validate(draft))
  const issue = HOTKEY_ERRORS.has(current.status)
  const pending = draft !== null && draft !== value
  const status = hotkeyStatusText(local || current, labels, t)
  const title = local?.spec ? local.spec + ' · ' + status : status
  const mode = manual ? t('hotkeyPress') : t('hotkeyType')
  const id = 'dsh-screenkit-' + field
  const active = current.active
  const busy = disabled || saving
  const focus = () => { input.current?.focus(); input.current?.select() }
  return h('div', { className: 'dsh-screenkit-row dsh-screenkit-hotkey' },
    h('div', { className: 'dsh-screenkit-rowText' },
      h('div', { className: 'dsh-screenkit-keyTitle' },
        h('label', { className: 'dsh-screenkit-label', htmlFor: id }, label),
        h('span', {
          id: id + '-status', role: 'status',
          className: 'dsh-screenkit-keyState' + (local || issue ? ' is-error' : !pending && current.status === 'registered' ? ' is-on' : ''),
        }, !local && pending ? (draft ? 'Enter · ' + t('save') : t('hotkeyUnset')) : title)),
      h('div', { className: 'dsh-screenkit-hint', id: id + '-hint' }, hint),
      (issue || local) && active ? h('div', { className: 'dsh-screenkit-keyActive' },
        t('hotkeyOn'), ' ', h('bdi', { dir: 'ltr' }, active),
        issue && !local && !disabled ? h('button', {
          type: 'button', disabled: busy, className: 'dsh-screenkit-keyLink',
          onClick: () => { void onCommit(active) },
        }, t('undo')) : null) : null),
    h('div', { className: 'dsh-screenkit-keyControls' },
      h('div', { className: 'dsh-screenkit-keyEditor' },
        h('button', { type: 'button', disabled: busy, 'aria-label': mode, title: mode,
          onMouseDown: e => e.preventDefault(), onClick: () => { setManual(!manual); focus() } },
          manual ? '⌨' : 'Aa'),
        h('input', {
          id, ref: input, type: 'text', maxLength: HOTKEY_MAX_LENGTH, value: draft ?? value, disabled: busy, readOnly: !manual,
          'aria-label': label, 'aria-describedby': id + '-status ' + id + '-hint',
          'aria-invalid': !!local || (issue && !pending), 'aria-keyshortcuts': 'Enter Escape',
          autoComplete: 'off', spellCheck: false, dir: 'ltr',
          placeholder: focused ? 'Ctrl+Alt+Q' : t('hotkeyUnset'),
          title: manual ? t('hotkeyType') : t('hotkeyPress'),
          onFocus: event => { setFocused(true); setRejected(null); event.target.select() },
          onBlur: () => { setFocused(false); setManual(false); void commit() },
          onChange: event => { if (manual) edit(event.target.value) },
          onPaste: event => {
            if (manual) return
            event.preventDefault()
            edit(event.clipboardData.getData('text/plain').trim().slice(0, HOTKEY_MAX_LENGTH))
          },
          onKeyDown: keyDown,
        }),
        h('button', { type: 'button', disabled: busy || !(draft ?? value), title: t('hotkeyClear'),
          'aria-label': t('hotkeyClear') + ' · ' + label, onMouseDown: e => e.preventDefault(),
          onClick: () => { edit(''); void commit() } }, '×')),
      issue && !disabled ? h('button', {
        className: 'dsh-screenkit-keyLink', type: 'button', disabled: busy || runtime.busy,
        onClick: () => { void runtime.retry(field) },
      }, t('retry')) : null,
      focused ? h('div', { className: 'dsh-screenkit-keyHelp' },
        manual ? t('hotkeyType') : t('hotkeyPress'), ' · Enter ', t('save'), ' · Esc ', t('pinHistoryShortenCancel')) : null))
}
