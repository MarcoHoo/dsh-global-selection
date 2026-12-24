import { h, useState } from '../react.js'
import { DEFAULTS, HOTKEY_FIELDS } from '../../config/settings.js'
import { AlertIcon } from '../components/Icons.js'
import { HotkeyRow } from '../components/HotkeyRow.js'
import { HOTKEY_ERRORS, hotkeyProblem } from '../hotkeys.js'
import { useHotkeys } from '../hooks/useHotkeys.js'

export function useHotkeySettings(form, visible, { value, disabled, setField, setError, t }, recording) {
  const runtime = useHotkeys(value, visible)
  const [resetting, setResetting] = useState(false)
  const labels = {
    hotkey: t('hotkeyLabel'), screenshotHotkey: t('screenshotHotkeyLabel'),
    pinHotkey: t('pinHotkeyLabel'), pinClickThroughHotkey: t('pinClickThroughHotkeyLabel'),
    recordingHotkey: recording.hotkeyLabel,
  }
  const hotkeyRow = (field, hint) => {
    const validate = spec => hotkeyProblem(value, runtime.items, field, spec)
    return h(HotkeyRow, {
      field, hint, label: labels[field], labels, value: value[field], inputClass: 'is-short',
      runtime, validate, t, disabled: disabled || resetting,
      onCommit: draft => {
        const next = draft.trim()
        if (disabled || resetting || validate(next)) return Promise.resolve(false)
        return setField(field, next)
      },
    })
  }
  const resetHotkeys = async () => {
    if (disabled || resetting) return
    setResetting(true)
    setError('')
    try {
      // One DSH namespace mutation avoids transient duplicates, even for
      // cyclic permutations of the defaults. Other preferences stay intact.
      const ops = HOTKEY_FIELDS.map(field => ({ op: 'set', path: [field], value: DEFAULTS[field] }))
      if (!await form.mutate(ops)) setError('saveFailed')
    } catch { setError('saveFailed') } finally { setResetting(false) }
  }
  return { hotkeyRow, tools: h(HotkeyTools, { t, runtime, value, labels, disabled, resetting, resetHotkeys }) }
}

export function HotkeyTools({ t, runtime, value, labels, disabled, resetting, resetHotkeys }) {
  const issues = HOTKEY_FIELDS.filter(field => HOTKEY_ERRORS.has(runtime.items[field]?.status))
  const defaults = HOTKEY_FIELDS.every(field => value[field] === DEFAULTS[field])
  return h('div', { className: 'dsh-screenkit-keyBar' + (issues.length || runtime.stopped || runtime.update ? ' has-issues' : '') },
    h('div', { className: 'dsh-screenkit-keySummary', role: 'status' },
      runtime.update && h('strong', null, h(AlertIcon), t('helperUpdate')),
      issues.length ? h('strong', null, h(AlertIcon), t('hotkeyIssues') + ' (' + issues.length + ')')
        : runtime.update ? null : runtime.stopped ? h('strong', null, h(AlertIcon), t('helperStopped'))
        : runtime.offline ? t('hotkeyOffline') : t('hotkeyPress'),
      ...issues.map(field => h('button', { key: field, className: 'dsh-screenkit-keyLink', type: 'button',
        onClick: event => {
          const el = event.currentTarget.closest('.dsh-screenkit-root').querySelector('#dsh-screenkit-' + field)
          el?.scrollIntoView({ block: 'center' })
          el?.focus({ preventScroll: true })
        },
      }, labels[field], ' ', h('bdi', { dir: 'ltr' }, value[field])))),
    h('div', { className: 'dsh-screenkit-keyActions' },
      (issues.length || (runtime.offline && !runtime.stopped && !runtime.update)) ? h('button', { className: 'dsh-screenkit-keyLink', type: 'button',
        disabled: disabled || runtime.busy || resetting,
        onClick: () => { void runtime.retry('*') },
      }, runtime.busy ? t('hotkeyChecking') : t('hotkeyRetry')) : null,
      h('button', { className: 'dsh-screenkit-keyLink', type: 'button',
        title: HOTKEY_FIELDS.map(k => labels[k] + '  ' + (DEFAULTS[k] || t('hotkeyUnset'))).join('\n'),
        disabled: disabled || resetting || defaults, onClick: () => { void resetHotkeys() },
      }, t('hotkeyReset'))))
}
