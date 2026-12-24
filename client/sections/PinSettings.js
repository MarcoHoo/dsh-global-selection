import { Fragment, h, useState } from '../react.js'
import { PIN_HISTORY_RETENTION_VALUES, shortensRetention } from '../../config/settings.js'
import { ConfirmRetentionDialog } from '../components/ConfirmRetentionDialog.js'
import { SaveDirRow } from '../components/SaveDirRow.js'
import { SelectRow } from '../components/SelectRow.js'

// Keep the dialog outside the screenshot card so the host cannot clip it.
export function useRetention({ value, setField, t }) {
  const [retentionConfirm, setRetentionConfirm] = useState(null)
  const labels = {
    '1d': t('pinHistoryRetention1d'), '3d': t('pinHistoryRetention3d'), '7d': t('pinHistoryRetention7d'),
    '1m': t('pinHistoryRetention1m'), forever: t('pinHistoryRetentionForever'),
  }
  const options = PIN_HISTORY_RETENTION_VALUES.map(value => ({ value, label: labels[value] }))
  const changeRetention = (next) => {
    if (shortensRetention(value.pinHistoryRetention, next)) {
      setRetentionConfirm(next)
      return
    }
    void setField('pinHistoryRetention', next)
  }
  const confirmRetentionChange = () => {
    const next = retentionConfirm
    setRetentionConfirm(null)
    if (next !== null) void setField('pinHistoryRetention', next)
  }
  const dialog = retentionConfirm !== null ? h(ConfirmRetentionDialog, {
    t, targetLabel: labels[retentionConfirm] || retentionConfirm,
    onCancel: () => setRetentionConfirm(null), onConfirm: confirmRetentionChange,
  }) : null
  return { options, dialog, changeRetention }
}

export function PinSettings({ value, disabled, t, directories, retention }) {
  return h(Fragment, null,
    h(SaveDirRow, {
      field: 'pinSaveDir', label: t('pinSaveDirLabel'), hint: t('pinSaveDirHint'), value: value.pinSaveDir,
      placeholder: t('pinSaveDirPlaceholder'), disabled, t, directories,
    }),
    h(SelectRow, {
      label: t('pinHistoryRetentionLabel'), hint: t('pinHistoryRetentionHint'), value: value.pinHistoryRetention,
      options: retention.options, disabled, onChange: retention.changeRetention,
    }))
}
