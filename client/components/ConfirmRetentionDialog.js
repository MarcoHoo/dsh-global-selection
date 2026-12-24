import { h, useEffect, useRef } from '../react.js'

export function ConfirmRetentionDialog({ t, targetLabel, onCancel, onConfirm }) {
  const dialogRef = useRef(null)
  useEffect(() => {
    const dialog = dialogRef.current
    const buttons = dialog ? Array.from(dialog.querySelectorAll('button:not(:disabled)')) : []
    const cancelButton = buttons[0] || dialog
    if (cancelButton && typeof cancelButton.focus === 'function') cancelButton.focus()
    const onKey = (event) => {
      if (event.key === 'Escape') {
        event.preventDefault(); event.stopPropagation(); onCancel()
        return
      }
      if (event.key !== 'Tab' || buttons.length === 0) return
      const index = buttons.indexOf(document.activeElement)
      if (event.shiftKey) {
        if (index <= 0) { event.preventDefault(); buttons[buttons.length - 1].focus() }
      } else if (index === buttons.length - 1 || index === -1) {
        event.preventDefault(); buttons[0].focus()
      }
    }
    document.addEventListener('keydown', onKey, true)
    return () => document.removeEventListener('keydown', onKey, true)
  }, [])
  return h('div', {
    className: 'dsh-screenkit-modalBackdrop', role: 'presentation',
    onMouseDown: (event) => { if (event.target === event.currentTarget) onCancel() },
  }, h('div', {
    className: 'dsh-screenkit-modal', role: 'dialog', 'aria-modal': 'true', tabIndex: -1, ref: dialogRef,
    'aria-labelledby': 'dsh-screenkit-retention-confirm-title', 'aria-describedby': 'dsh-screenkit-retention-confirm-desc',
  },
    h('h3', { id: 'dsh-screenkit-retention-confirm-title', className: 'dsh-screenkit-modalTitle' }, t('pinHistoryShortenTitle')),
    h('p', { id: 'dsh-screenkit-retention-confirm-desc', className: 'dsh-screenkit-modalText' }, t('pinHistoryShortenMessage')),
    h('p', { className: 'dsh-screenkit-modalTarget' }, t('pinHistoryShortenTargetPrefix'), ' ', h('strong', null, targetLabel)),
    h('div', { className: 'dsh-screenkit-modalActions' },
      h('button', { type: 'button', className: 'dsh-screenkit-modalButton', onClick: onCancel }, t('pinHistoryShortenCancel')),
      h('button', { type: 'button', className: 'dsh-screenkit-modalButton is-primary', onClick: onConfirm }, t('pinHistoryShortenConfirm')))))
}
