import { Fragment, h } from '../react.js'
import { SparkleMark } from '../components/Icons.js'
import { LanguageRow } from '../components/LanguageRow.js'

export function GeneralSettings({ value, t, code, setField, disabled }) {
  return h(Fragment, null,
    h('div', { className: 'dsh-screenkit-hero' },
      h('div', { className: 'dsh-screenkit-heroIcon' }, h(SparkleMark)),
      h('div', { className: 'dsh-screenkit-heroText' },
        h('div', { className: 'dsh-screenkit-heroTitle' }, t('heroTitle')),
        h('div', { className: 'dsh-screenkit-heroDesc' }, t('heroDesc'))),
      h('div', { className: `dsh-screenkit-status${value.enabled ? ' is-on' : ''}`, role: 'status' },
        h('span', { className: 'dsh-screenkit-statusDot' }),
        value.enabled ? t('heroOn') : t('heroOff'))),
    h('div', { className: 'dsh-screenkit-card dsh-screenkit-languageCard' },
      h(LanguageRow, { t, code, value: value.uiLanguage, disabled,
        onChange: next => { void setField('uiLanguage', next) },
      })))
}
