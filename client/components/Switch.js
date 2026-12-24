import { h } from '../react.js'

export function Switch({ label, hint, checked, onChange, disabled }) {
  return h('div', { className: 'dsh-screenkit-row' },
    h('div', { className: 'dsh-screenkit-rowText' },
      h('div', { className: 'dsh-screenkit-label' }, label),
      hint ? h('div', { className: 'dsh-screenkit-hint' }, hint) : null),
    h('div', { className: 'dsh-screenkit-control' },
      h('button', {
        type: 'button',
        role: 'switch',
        className: 'dsh-screenkit-switch',
        'aria-label': label,
        'aria-checked': checked,
        disabled: !!disabled,
        onClick: () => { if (!disabled) onChange(!checked) },
      }, h('span', { className: 'dsh-screenkit-thumb' }))))
}
