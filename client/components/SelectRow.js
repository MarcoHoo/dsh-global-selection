import { h } from '../react.js'
import { ChevronDown } from './Icons.js'

export function SelectRow({ label, hint, value, options, onChange, disabled }) {
  return h('div', { className: 'dsh-screenkit-row' },
    h('div', { className: 'dsh-screenkit-rowText' },
      h('div', { className: 'dsh-screenkit-label' }, label),
      hint ? h('div', { className: 'dsh-screenkit-hint' }, hint) : null),
    h('div', { className: 'dsh-screenkit-control' },
      h('div', { className: 'dsh-screenkit-selectWrap' },
        h('select', {
          className: 'dsh-screenkit-select',
          'aria-label': label,
          value,
          disabled: !!disabled,
          onChange: (event) => { onChange(event.target.value) },
        }, options.map((option) => h('option', { key: option.value, value: option.value }, option.label))),
        h('span', { className: 'dsh-screenkit-chevron' }, h(ChevronDown)))))
}
