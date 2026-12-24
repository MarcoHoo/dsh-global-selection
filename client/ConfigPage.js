import { h } from './react.js'
import { name as PACKAGE_NAME } from '../package.json'
import { CSS } from './styles/index.js'
import { RECORDING_SETTINGS } from './i18n.js'
import { useConfig } from './hooks/useConfig.js'
import { useSaveDirs } from './hooks/useSaveDirs.js'
import { AlertIcon } from './components/Icons.js'
import { GeneralSettings } from './sections/GeneralSettings.js'
import { useHotkeySettings } from './sections/HotkeySettings.js'
import { TranslationSettings } from './sections/TranslationSettings.js'
import { ScreenshotSettings } from './sections/ScreenshotSettings.js'
import { useRetention } from './sections/PinSettings.js'
import { RecordingSettings } from './sections/RecordingSettings.js'

export function ConfigPage({ configForm: form, view }) {
  const config = useConfig(form)
  const { snapshot, value, t, code, disabled, error, setField, commitInteger } = config
  const recording = RECORDING_SETTINGS[code] || RECORDING_SETTINGS['en-US']
  const visible = !!form && (view === undefined || view === 'page')
  const { hotkeyRow, tools } = useHotkeySettings(form, visible && snapshot.status === 'ready', config, recording)
  const directories = useSaveDirs(config)
  const retention = useRetention(config)

  if (!visible) return null
  if (snapshot.status === 'loading' && snapshot.value === undefined) {
    return h('div', { className: 'dsh-screenkit-root' },
      h('style', null, CSS),
      h('div', { className: 'dsh-screenkit-loading', role: 'status' }, t('loading')))
  }
  if (snapshot.status === 'unavailable') {
    return h('div', { className: 'dsh-screenkit-root' },
      h('style', null, CSS),
      h('div', { className: 'dsh-screenkit-loading' }, t('unavailable')))
  }

  const common = { value, disabled, t, setField }
  return h('div', { className: 'dsh-screenkit-root', 'data-plugin': PACKAGE_NAME, lang: code, dir: ['ar', 'fa', 'ur'].includes(code) ? 'rtl' : 'ltr' },
    h('style', null, CSS),
    h(GeneralSettings, { ...common, code }),
    tools,
    error ? h('div', { className: 'dsh-screenkit-error', role: 'alert' }, h(AlertIcon), h('span', null, t(error))) : null,
    disabled ? h('div', { className: 'dsh-screenkit-error', role: 'status' }, h(AlertIcon), h('span', null, t('readOnly'))) : null,
    h(TranslationSettings, { ...common, code, commitInteger, hotkeyRow }),
    h(ScreenshotSettings, { ...common, commitInteger, hotkeyRow, directories, retention }),
    h(RecordingSettings, { ...common, recording, hotkeyRow, directories }),
    retention.dialog,
    h('div', { className: 'dsh-screenkit-foot' }, t('footer')))
}
