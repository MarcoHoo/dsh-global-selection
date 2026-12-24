// The client factory is per DSH registration. Injections can be withdrawn
// independently while the settings page remains mounted.
export let desktopFilesRemote = null
export let desktopShortcuts = null

export function connectDesktop(ctx) {
  ctx.inject(['shortcuts'], scope => {
    const service = scope.shortcuts
    if (typeof service?.recording !== 'function') return
    desktopShortcuts = service
    scope.effect(() => () => {
      if (desktopShortcuts === service) desktopShortcuts = null
    }, 'dsh-screenkit: desktop shortcut editor')
  })

  ctx.inject(['remote', 'remote.desktopFiles'], (scope) => {
    const remote = scope.remote.desktopFiles
    desktopFilesRemote = remote
    scope.effect(() => () => {
      if (desktopFilesRemote === remote) desktopFilesRemote = null
    }, 'dsh-screenkit: desktop files')
  })
}
