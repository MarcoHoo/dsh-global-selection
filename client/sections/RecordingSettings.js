import { h } from '../react.js'
import { RECORDING_QUALITY_VALUES } from '../../config/settings.js'
import { SaveDirRow } from '../components/SaveDirRow.js'
import { SegmentedRow } from '../components/SegmentedRow.js'

export function RecordingSettings({ value, t, recording, disabled, setField, directories, hotkeyRow }) {
  return h('section', { className: 'dsh-screenkit-group', 'aria-labelledby': 'dsh-screenkit-recording-title' },
    h('h3', { id: 'dsh-screenkit-recording-title', className: 'dsh-screenkit-groupTitle' }, recording.settingsTitle),
    h('div', { className: 'dsh-screenkit-card' },
      hotkeyRow('recordingHotkey', recording.hotkeyHint),
      h(SegmentedRow, {
        label: recording.qualityLabel, hint: recording.qualityHint, value: value.recordingQuality, disabled,
        options: RECORDING_QUALITY_VALUES.map(level => ({ value: level, label: recording[level] })),
        onChange: (next) => { void setField('recordingQuality', next) },
      }),
      h(SaveDirRow, {
        field: 'recordingSaveDir', label: recording.saveDirLabel, hint: recording.saveDirHint,
        value: value.recordingSaveDir, placeholder: 'D:\\Recordings', disabled, t, directories,
      })))
}
