import { useState } from '../react.js'
import { desktopFilesRemote } from '../services/desktop.js'

function isAbsoluteWindowsPath(path) {
  const drive = /^[A-Za-z]:[\\/]/.test(path)
  const share = /^\\\\[^\\/]+[\\/][^\\/]+/.test(path)
  return (drive || share) && !/[<>:"|?*\x00-\x1f]/.test(drive ? path.slice(2) : path)
}

export function useSaveDirs({ value, setField, setError }) {
  const [openingFolder, setOpeningFolder] = useState(null)
  const validateSaveDir = (draft) => {
    const next = String(draft ?? '').trim()
    if (!next) return { path: '', error: 'pinSaveDirEmpty' }
    if (!isAbsoluteWindowsPath(next)) return { path: '', error: 'pinSaveDirAbsolute' }
    return { path: next, error: '' }
  }
  const commitSaveDir = (field, draft) => {
    const checked = validateSaveDir(draft)
    if (checked.error) { setError(checked.error); return Promise.resolve(false) }
    return setField(field, checked.path)
  }
  const openSaveDir = async (field, draft) => {
    const checked = validateSaveDir(draft)
    if (checked.error) { setError(checked.error); return }
    setError('')
    setOpeningFolder(field)
    try {
      if (checked.path !== value[field].trim()) {
        const ok = await setField(field, checked.path)
        if (!ok) return
        await new Promise((resolve) => setTimeout(resolve, 250))
      }
      if (!desktopFilesRemote) throw new Error('desktopFiles unavailable')
      const result = await desktopFilesRemote.open({ path: checked.path }, new AbortController().signal)
      if (!result || !result.ok) throw new Error('desktopFiles.open failed')
    } catch (_error) {
      setError('pinSaveDirOpenFailed')
    } finally {
      setOpeningFolder(null)
    }
  }
  return { commitSaveDir, openSaveDir, openingFolder }
}
