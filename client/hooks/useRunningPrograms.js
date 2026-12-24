import { useEffect, useState } from '../react.js'
import { compatibilityRequest } from '../services/compatibilityApi.js'

export function useRunningPrograms() {
  const [programs, setPrograms] = useState(null)
  const [generation, setGeneration] = useState(0)
  useEffect(() => {
    const controller = new AbortController()
    const { signal } = controller
    async function load() {
      try {
        const { ok, data } = await compatibilityRequest({ action: 'listPrograms' }, signal)
        if (!signal.aborted) setPrograms(ok && Array.isArray(data?.programs) ? data.programs : false)
      } catch {
        if (!signal.aborted) setPrograms(false)
      }
    }
    void load()
    return () => controller.abort()
  }, [generation])
  const refresh = () => {
    setPrograms(null)
    setGeneration(n => n + 1)
  }
  return { programs, refresh }
}
