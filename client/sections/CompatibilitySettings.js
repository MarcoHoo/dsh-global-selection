import { Fragment, h, useState } from '../react.js'
import { CAPTURE_MODES, CAPTURE_RULES } from '../../config/capture-policy.js'
import { useCompatibility } from '../hooks/useCompatibility.js'
import { ChevronDown, ChevronRight } from '../components/Icons.js'
import { ProgramField } from '../components/ProgramField.js'
import { Switch } from '../components/Switch.js'
import { SelectRow } from '../components/SelectRow.js'

export function CompatibilitySettings({ t, disabled }) {
  const [open, setOpen] = useState(false)
  const { state, busy, error, locked, blocked, request, update, confirm, setConfirm } = useCompatibility(open, disabled)
  const [name, setName] = useState('')
  const [rule, setRule] = useState('manual')
  const [target, setTarget] = useState('')
  const choices = (values, labels) => Object.fromEntries(values.map(value => [value, labels[value]]))
  const labels = choices(CAPTURE_RULES, { auto: t('policyAuto'), manual: t('policyManual'), off: t('policyOff') })
  const modes = choices(CAPTURE_MODES, { safe: t('policySafe'), balanced: t('policyBalanced'), compatible: t('policyCompatible') })
  const descriptions = { safe: t('policySafeHint'), balanced: t('policyBalancedHint'), compatible: t('policyCompatibleHint') }
  const errors = { incompatible: t('helperUpdate'), invalid: t('policyInvalid'), storage: t('saveError'), changed: t('policyChanged'), offline: t('policyOffline') }
  const button = (title, action, inactive = blocked) => h('button', {
    className: 'dsh-screenkit-keyLink', type: 'button', onClick: action, disabled: !!inactive,
  }, title)
  const choose = (label, value, onChange, options = labels) =>
    h('div', { className: 'dsh-screenkit-selectWrap' },
      h('select', { className: 'dsh-screenkit-select', 'aria-label': label, value, disabled: !!blocked,
        onChange: event => onChange(event.target.value) },
      Object.entries(options).map(([key, title]) => h('option', { key, value: key }, title))),
      h('span', { className: 'dsh-screenkit-chevron' }, h(ChevronDown)))
  const catalog = state?.catalog || []
  const builtIns = catalog.filter(item => item.locked)
  const groups = catalog.filter(item => !item.locked)
  const group = groups.find(item => item.key === target)
  const names = Object.keys(state?.rules || {}).sort()
  const typed = name.trim()
  const namedGroup = groups.find(item => item.label.toLowerCase() === typed.toLowerCase())
  const app = group?.key || namedGroup?.key || typed
  const save = async () => {
    if (!blocked && app && await update('set', rule, app)) {
      setName('')
      setTarget('')
    }
  }
  const members = item => item.members.map(member => member + '.exe').join(' · ')
  const fold = (title, items, content) => h('details', { className: 'dsh-screenkit-policyFold' },
    h('summary', null, h(ChevronRight), title,
      h('span', { className: 'dsh-screenkit-policyCount' }, String(items.length))),
    content)
  const ruleRow = key => {
    const item = groups.find(g => g.key === key)
    const label = item?.label || key + '.exe'
    const value = state.rules[key]
    const parent = groups.find(g => g.members.includes(key))
    const groupValue = parent && state.rules[parent.key]
    const limited = (groupValue === 'off' && value !== 'off') || (groupValue === 'manual' && value === 'auto')
    const status = state.paused.includes(key) ? t('paused') :
      limited ? parent.label + ' · ' + labels[groupValue] : ''
    return h('div', { className: 'dsh-screenkit-policyLine dsh-screenkit-policyRule', key },
      h('div', null,
        h('span', { dir: 'auto', title: item && members(item) }, label),
        item && h('div', { className: 'dsh-screenkit-hint' }, t('policyWpsHint')),
        status && h('div', { className: 'dsh-screenkit-keyState is-error' }, status)),
      choose(label, value, next => update(next ? 'set' : 'remove', next || undefined, key),
        { '': t('policyDefault'), ...labels }),
      button(t('policyRemove'), () => update('remove', undefined, key)))
  }
  return h('details', { className: 'dsh-screenkit-advanced dsh-screenkit-policy',
    onToggle: event => {
      if (event.target !== event.currentTarget) return
      setOpen(event.currentTarget.open)
      setConfirm(false)
    } },
    h('summary', null,
      h('span', { className: 'dsh-screenkit-advancedArrow' }, h(ChevronRight)),
      h('span', { className: 'dsh-screenkit-advancedTitle' }, t('policyTitle')),
      h('span', { className: 'dsh-screenkit-advancedDesc' }, state?.paused.length
        ? t('paused') + ' · ' + state.paused.length : t('policyScope'))),
    open && h('div', { className: 'dsh-screenkit-advancedBody', 'aria-busy': busy },
      !state && !error && h('p', { role: 'status' }, t('hotkeyChecking')),
      (state?.storageError || error) && h('div', { className: 'dsh-screenkit-policyLine', role: 'alert' },
        h('span', { className: 'dsh-screenkit-keyState is-error' }, state?.storageError ? t('policyCorrupt') : errors[error]),
        error === 'offline' && button(t('retry'), () => request(), false)),
      state && h(Fragment, null,
        h(SelectRow, { label: t('policyMode'), hint: descriptions[state.mode], value: state.mode,
          options: Object.entries(modes).map(([value, label]) => ({ value, label })),
          onChange: value => update('mode', value), disabled: blocked }),
        h(Switch, { label: t('policyProtect'), hint: t('policyProtectHint'), checked: state.protect,
          onChange: next => update('protect', String(next)), disabled: blocked }),
        h('div', { className: 'dsh-screenkit-label' }, t('policyRules')),
        h('div', { className: 'dsh-screenkit-hint' }, t('policyRuleHint')),
        names.map(ruleRow),
        h('div', { className: 'dsh-screenkit-policyLine dsh-screenkit-policyAdd' },
          choose(t('policyTarget'), target, setTarget, {
            '': t('policyProcess'), ...Object.fromEntries(groups.map(item => [item.key, item.label])),
          }),
          group
            ? h('div', { className: 'dsh-screenkit-hint', title: members(group) }, t('policyWpsHint'))
            : h(ProgramField, { t, value: name, onChange: setName, onSave: save, disabled: !!blocked,
              rules: state.rules, labels, setRule, programsAvailable: state.programsAvailable }),
          choose(t('policyRules'), rule, setRule),
          button(t('save'), save, blocked || !app)),
        builtIns.length > 0 && fold(t('policyBuiltIn'), builtIns, builtIns.map(item =>
          h('div', { className: 'dsh-screenkit-policyLine', key: item.key },
            h('div', null, h('strong', { dir: 'auto', title: members(item) }, item.label),
              h('div', { className: 'dsh-screenkit-hint' }, t('policyLockedHint'))),
            h('span', { className: 'dsh-screenkit-hint' }, t('policyOff'))))),
        fold(t('policyPausedApps'), state.paused, state.paused.length ? state.paused.map(key =>
          h('div', { className: 'dsh-screenkit-policyLine', key },
            h('span', { dir: 'auto' }, key + '.exe'),
            button(t('resumeSelection'), () => update('resume', undefined, key))))
          : h('div', { className: 'dsh-screenkit-hint' }, t('policyNonePaused'))),
        h('div', { className: 'dsh-screenkit-policyLine' },
          confirm && h('span', { role: 'status' }, t('policyResetHint')),
          confirm && button(t('pinHistoryShortenCancel'), () => setConfirm(false), busy),
          button(t('policyReset'), () => confirm ? update('reset') : setConfirm(true), locked)))))
}
