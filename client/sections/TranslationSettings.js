import { h } from '../react.js'
import { DEFAULTS, SETTINGS } from '../../config/settings.js'
import { ChevronRight } from '../components/Icons.js'
import { DraftRow } from '../components/DraftRow.js'
import { LanguageRow } from '../components/LanguageRow.js'
import { SegmentedRow } from '../components/SegmentedRow.js'
import { Switch } from '../components/Switch.js'
import { CompatibilitySettings } from './CompatibilitySettings.js'

export function TranslationSettings({ value, setField, disabled, t, code, commitInteger, hotkeyRow }) {
  const labels = { dark: t('appearanceDark'), light: t('appearanceLight'), system: t('appearanceSystem') }
  const appearances = SETTINGS.appearance.values.map(value => ({ value, label: labels[value] }))
  return h('section', { className: 'dsh-screenkit-group', 'aria-labelledby': 'dsh-screenkit-selection-translation-title' },
    h('h3', { id: 'dsh-screenkit-selection-translation-title', className: 'dsh-screenkit-groupTitle' }, t('groupSelectionTranslation')),
    h('div', { className: 'dsh-screenkit-card dsh-screenkit-selectionCard' },
      h(Switch, {
        label: t('enabledLabel'), hint: t('enabledHint'), checked: value.enabled, disabled,
        onChange: (next) => { void setField('enabled', next) },
      }),
      h(Switch, {
        label: t('autoCaptureLabel'), hint: t('autoCaptureHint'), checked: value.autoCapture, disabled,
        onChange: (next) => { void setField('autoCapture', next) },
      }),
      h(DraftRow, {
        label: t('toolbarTimeoutLabel'), hint: t('toolbarTimeoutHint'),
        value: String(value.toolbarTimeoutSeconds), placeholder: String(DEFAULTS.toolbarTimeoutSeconds),
        disabled, maxLength: SETTINGS.toolbarTimeoutSeconds.inputLength, inputClass: 'is-number', onCommit: commitInteger('toolbarTimeoutSeconds', 'toolbarTimeoutInvalid'),
      }),
      hotkeyRow('hotkey', t('hotkeyHint')),
      h(Switch, {
        label: t('skipDSHLabel'), hint: t('skipDSHHint'), checked: value.skipDSH, disabled,
        onChange: (next) => { void setField('skipDSH', next) },
      }),
      h(LanguageRow, {
        t, code, target: true, value: value.targetLanguage, disabled,
        onChange: next => { void setField('targetLanguage', next) },
      }),
      h(Switch, {
        label: t('showSourceLabel'), hint: t('showSourceHint'), checked: value.showSource, disabled,
        onChange: (next) => { void setField('showSource', next) },
      }),
      h(SegmentedRow, {
        label: t('appearanceLabel'), hint: t('appearanceHint'), value: value.appearance,
        options: appearances, disabled, onChange: (next) => { void setField('appearance', next) },
      })),

    h(CompatibilitySettings, { t, disabled }),
    h('details', { className: 'dsh-screenkit-advanced' },
      h('summary', null,
        h('span', { className: 'dsh-screenkit-advancedArrow' }, h(ChevronRight)),
        h('span', { className: 'dsh-screenkit-advancedTitle' }, t('advancedTitle')),
        h('span', { className: 'dsh-screenkit-advancedDesc' }, t('advancedDesc'))),
      h('div', { className: 'dsh-screenkit-advancedBody' },
        h(DraftRow, {
          label: t('promptLabel'), hint: t('promptHint'), value: value.translatePrompt,
          placeholder: t('promptPlaceholder'), disabled, multiline: true,
          maxLength: SETTINGS.translatePrompt.maxLength,
          onCommit: (draft) => setField('translatePrompt', draft),
        }),
        h(DraftRow, {
          label: t('providerLabel'), hint: t('providerHint'), value: value.provider, disabled,
          placeholder: t('providerPlaceholder'), maxLength: SETTINGS.provider.maxLength,
          onCommit: draft => setField('provider', draft.trim()),
        }),
        h(DraftRow, {
          label: t('modelLabel'), hint: t('modelHint'), value: value.model, disabled,
          placeholder: t('modelPlaceholder'), maxLength: SETTINGS.model.maxLength, inputClass: 'is-model',
          onCommit: draft => setField('model', draft.trim()),
        }))))
}
