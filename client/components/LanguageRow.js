import { h, useMemo } from '../react.js'
import { LANGUAGE_SEARCH_ALIASES, LEGACY_TARGETS, UI_LANGUAGES } from '../../languages.js'
import { MESSAGES, SYSTEM_LANGUAGE } from '../i18n.js'
import { ChevronDown } from './Icons.js'
import { SearchableSelect, filterOptions, useSelectPopup } from './SearchableSelect.js'

function languageOptions(code, t, target) {
  const options = Object.entries(UI_LANGUAGES).map(([value, label]) => {
    const name = t('target.' + value)
    const english = MESSAGES['en-US']['target.' + value]
    const search = [label, name, value, english, LANGUAGE_SEARCH_ALIASES[value]].join(' ').toLowerCase()
    return { value, label, name, search }
  })
  const auto = target ? t('targetAuto') : t('languageAuto')
  return [
    { value: 'auto', label: auto, name: target ? t('target.' + code) : UI_LANGUAGES[SYSTEM_LANGUAGE],
      search: ('auto ' + auto).toLowerCase() },
    ...options.sort((a, b) => a.label.localeCompare(b.label, code)),
  ]
}

function filterLanguages(options, query) {
  const term = query.replaceAll('_', '-')
  const filtered = filterOptions(options, term)
  const preferred = Object.hasOwn(LEGACY_TARGETS, term) ? LEGACY_TARGETS[term].toLowerCase() : term
  const exact = filtered.findIndex(option => option.value.toLowerCase() === preferred)
  if (exact > 0) filtered.unshift(...filtered.splice(exact, 1))
  return filtered
}

export function LanguageRow({ t, code, value, disabled, onChange, target = false }) {
  const id = target ? 'dsh-screenkit-target' : 'dsh-screenkit-language'
  const popup = useSelectPopup(disabled)
  const options = useMemo(() => languageOptions(code, t, target).map(option => ({
    ...option, selected: option.value === value,
  })), [code, t, target, value])
  const index = options.findIndex(option => option.selected)
  const current = options[index] || options[0]
  const select = option => {
    popup.dismiss()
    if (option.value !== value) onChange(option.value)
  }
  return h('div', { className: 'dsh-screenkit-row' },
    h('div', { className: 'dsh-screenkit-rowText' },
      h('div', { className: 'dsh-screenkit-label', id: id + '-label' }, target ? t('targetLabel') : t('languageLabel')),
      h('div', { className: 'dsh-screenkit-hint' }, target ? t('targetHint') : t('languageHint'))),
    h('div', { className: 'dsh-screenkit-language', 'data-field': target ? 'targetLanguage' : 'uiLanguage',
      ...popup.handlers },
      h('button', {
        type: 'button', ref: popup.trigger, disabled, className: 'dsh-screenkit-select',
        'aria-labelledby': id + '-label ' + id + '-current',
        'aria-expanded': popup.open, 'aria-haspopup': 'listbox', onClick: popup.open ? popup.dismiss : popup.show,
      }, h('span', { id: id + '-current' },
        h('bdi', null, target && value !== 'auto' ? current.name : current.label),
        value === 'auto' ? h('bdi', null, ' · ' + current.name) : null),
        h('span', { className: 'dsh-screenkit-chevron' }, h(ChevronDown))),
      popup.open && h(SearchableSelect, {
        id: id + '-list', above: popup.above, options, initialIndex: index, filter: filterLanguages,
        label: t('languageSearch'), labelledBy: id + '-label', empty: t('noResults'), onSelect: select,
        renderOption: option => [
          h('bdi', { lang: option.value === 'auto' ? code : option.value }, option.label),
          option.name !== option.label && h('bdi', null, option.name),
          option.selected && h('span', { 'aria-hidden': true }, '✓'),
        ],
      })))
}
