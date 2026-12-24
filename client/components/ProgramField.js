import { h } from '../react.js'
import { MAX_PROGRAM_INPUT } from '../../config/capture-policy.js'
import { useRunningPrograms } from '../hooks/useRunningPrograms.js'
import { ChevronDown, Svg } from './Icons.js'
import { SearchableSelect, useSelectPopup } from './SearchableSelect.js'

const programKey = name => name.trim().replace(/\.exe$/i, '').toLowerCase()

function RunningProgramMenu({ t, above, value, onSelect, rules, labels }) {
  const { programs, refresh } = useRunningPrograms()
  const selected = programKey(value)
  const busy = programs === null
  const options = (programs || []).map(name => ({
    value: name, search: name.toLowerCase(), selected: selected === programKey(name),
  }))
  return h(SearchableSelect, {
    id: 'dsh-screenkit-program-list', above, options, busy, label: t('policyRunning'),
    empty: busy ? t('hotkeyChecking') : programs === false ? t('policyProgramsError') : t('policyNoPrograms'),
    onSelect: option => onSelect(option.value),
    renderOption: ({ value: name }) => {
      const key = programKey(name)
      return [h('bdi', { dir: 'ltr' }, name), Object.hasOwn(rules, key) && h('small', null, labels[rules[key]])]
    },
    renderSearch: (input, focus) => h('div', { className: 'dsh-screenkit-programSearch' },
      h(Svg, { size: 14, stroke: 'currentColor', strokeWidth: 1.5 },
        h('circle', { cx: 6.7, cy: 6.7, r: 4.8 }),
        h('path', { d: 'M10.25 10.25L14 14', strokeLinecap: 'round' })),
      input,
      h('button', { type: 'button', className: 'dsh-screenkit-keyLink', disabled: busy,
        title: t('policyRefresh'), 'aria-label': t('policyRefresh'),
        onClick: () => { focus(); refresh() } },
        h(Svg, { size: 15, viewBox: '0 0 16 16' },
          h('path', { d: 'M14 2v4h-4M13.6 6A6 6 0 1 0 14 9.5', stroke: 'currentColor',
            strokeWidth: 1.5, strokeLinecap: 'round', strokeLinejoin: 'round' })))),
  })
}

export function ProgramField({ t, disabled, value, onChange, onSave, rules, labels, setRule, programsAvailable = true }) {
  const popup = useSelectPopup(disabled || !programsAvailable, 335)
  const select = name => {
    const key = programKey(name)
    onChange(name)
    if (Object.hasOwn(rules, key)) setRule(rules[key])
    popup.dismiss()
  }
  return h('div', { className: 'dsh-screenkit-program', ...popup.handlers },
    h('input', { className: 'dsh-screenkit-input', ref: popup.trigger, value, maxLength: MAX_PROGRAM_INPUT, disabled,
      'aria-label': t('policyProcess'), placeholder: 'example.exe', autoComplete: 'off', spellCheck: false,
      onFocus: popup.close, onChange: event => onChange(event.target.value),
      onKeyDown: event => {
        if (event.nativeEvent?.isComposing) return
        if (event.key === 'ArrowDown') { event.preventDefault(); popup.show() }
        if (event.key === 'Enter') { event.preventDefault(); void onSave() }
      } }),
    h('button', { type: 'button', disabled: disabled || !programsAvailable, 'aria-label': t('policyRunning'),
      title: programsAvailable ? t('policyRunning') : t('helperUpdate'),
      'aria-expanded': popup.open, 'aria-haspopup': 'listbox', onClick: popup.open ? popup.dismiss : popup.show },
      h(ChevronDown)),
    popup.open && h(RunningProgramMenu, { t, above: popup.above, value, onSelect: select, rules, labels }))
}
