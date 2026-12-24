import { h } from '../react.js'

export function SegmentedRow({ label, hint, value, options, onChange, disabled }) {
  return h('div', { className: 'dsh-screenkit-row' },
    h('div', { className: 'dsh-screenkit-rowText' },
      h('div', { className: 'dsh-screenkit-label' }, label),
      hint ? h('div', { className: 'dsh-screenkit-hint' }, hint) : null),
    h('div', { className: 'dsh-screenkit-control' },
      h('div', { className: 'dsh-screenkit-segmented', role: 'group', 'aria-label': label },
        options.map((option) => h('button', {
          key: option.value,
          type: 'button',
          className: 'dsh-screenkit-segment',
          'aria-pressed': value === option.value,
          disabled: !!disabled,
          onClick: () => { if (!disabled && value !== option.value) onChange(option.value) },
        }, option.label)))))
}
