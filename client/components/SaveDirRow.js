import { h } from '../react.js'
import { SETTINGS } from '../../config/settings.js'
import { DraftRow } from './DraftRow.js'

export function SaveDirRow({ field, label, hint, placeholder, value, disabled, t, directories }) {
  const { commitSaveDir, openSaveDir, openingFolder } = directories
  const spec = SETTINGS[field]
  return h(DraftRow, {
    label, hint, placeholder, value, disabled, inputClass: 'is-path', maxLength: spec.inputLength ?? spec.maxLength,
    onCommit: draft => commitSaveDir(field, draft),
    actionLabel: openingFolder === field ? t('pinSaveDirOpening') : t('pinSaveDirOpen'),
    actionBusy: openingFolder !== null,
    onAction: draft => openSaveDir(field, draft),
  })
}
