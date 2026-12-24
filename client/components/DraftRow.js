import { h, useCallback, useEffect, useRef, useState } from '../react.js'

/**
 * Text field that keeps local draft state while focused and commits on
 * blur / Enter. Committing restarts the Host row, so the draft survives
 * until the accepted snapshot comes back.
 */
export function DraftRow({
  label, hint, value, placeholder, onCommit, disabled,
  multiline = false, maxLength, inputClass = '',
  ariaLabel, actionLabel, actionBusy = false, onAction,
}) {
  const [draft, setDraft] = useState(value)
  const focusedRef = useRef(false)
  const committingRef = useRef(false)
  const latestRef = useRef(value)
  latestRef.current = value

  useEffect(() => {
    if (!focusedRef.current) setDraft(value)
  }, [value])

  const commit = useCallback(async () => {
    if (committingRef.current) return
    if (draft === latestRef.current) return
    committingRef.current = true
    try {
      const ok = await onCommit(draft)
      if (!ok) setDraft(latestRef.current)
    } finally {
      committingRef.current = false
    }
  }, [draft, onCommit])

  const handleKeyDown = (event) => {
    if (event.key === 'Enter' && !event.nativeEvent?.isComposing) {
      if (!multiline || event.ctrlKey || event.metaKey) {
        event.preventDefault()
        void commit()
      }
    }
    if (event.key === 'Escape' && focusedRef.current) {
      focusedRef.current = false
      setDraft(latestRef.current)
      event.currentTarget.blur()
    }
  }

  const commonProps = {
    'aria-label': ariaLabel || label,
    value: draft,
    placeholder,
    maxLength,
    disabled: !!disabled,
    spellCheck: false,
    inputMode: inputClass === 'is-number' ? 'numeric' : undefined,
    onFocus: () => { focusedRef.current = true },
    onBlur: () => {
      if (!focusedRef.current) return
      focusedRef.current = false
      void commit()
    },
    onKeyDown: handleKeyDown,
    onChange: (event) => { setDraft(event.target.value) },
  }

  if (multiline) {
    return h('div', { className: 'dsh-screenkit-row is-stacked' },
      h('div', { className: 'dsh-screenkit-rowText' },
        h('div', { className: 'dsh-screenkit-label' }, label),
        hint ? h('div', { className: 'dsh-screenkit-hint' }, hint) : null),
      h('div', { className: 'dsh-screenkit-field' },
        h('textarea', { ...commonProps, className: 'dsh-screenkit-textarea', rows: 4 })))
  }

  return h('div', { className: 'dsh-screenkit-row' },
    h('div', { className: 'dsh-screenkit-rowText' },
      h('div', { className: 'dsh-screenkit-label' }, label),
      hint ? h('div', { className: 'dsh-screenkit-hint' }, hint) : null),
    h('div', { className: 'dsh-screenkit-control' },
      h('input', { ...commonProps, type: 'text', className: `dsh-screenkit-input ${inputClass}` }),
      actionLabel ? h('button', {
        type: 'button',
        className: 'dsh-screenkit-openDir',
        title: actionLabel,
        'aria-label': actionLabel,
        disabled: !!disabled || !!actionBusy,
        onMouseDown: (event) => { event.preventDefault() },
        onClick: () => { if (!disabled && !actionBusy && typeof onAction === 'function') onAction(draft) },
      }, actionLabel) : null))
}
