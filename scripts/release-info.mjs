// package.json is the sole source of the plugin version. The DSH engine
// range and the IPC protocol have independent lifetimes.
export function releaseInfo(pkg) {
  if (pkg.name !== 'dsh-screenkit') throw new Error('Unexpected DSH package id')
  const parts = /^((?:0|[1-9]\d*)\.(?:0|[1-9]\d*)\.(?:0|[1-9]\d*))(?:-[0-9a-z.-]+)?$/i.exec(pkg.version)
  if (!parts || parts[1].split('.').some(n => Number(n) >= 65535)) throw new Error('Invalid Windows assembly version')
  const tag = 'v' + pkg.version
  const zip = pkg.name + '-' + tag + '.zip'
  const repo = pkg.repository.url.replace(/\.git$/, '')
  const url = repo + '/releases/download/' + tag + '/' + zip
  return { tag, zip, url, assembly: parts[1] + '.0' }
}

function exactlyOnce(text, regexp, replacement, label) {
  if (Array.from(text.matchAll(regexp)).length !== 1) throw new Error('Expected one ' + label)
  return text.replace(regexp, replacement)
}

export function syncGuide(guide, pkg) {
  const { tag, url } = releaseInfo(pkg)
  const next = exactlyOnce(guide, /\*\*v\d+\.\d+\.\d+(?:-[a-z0-9.-]+)?\*\*/gi, '**' + tag + '**', 'README release heading')
  return exactlyOnce(next, /\[([^\]\n]*?\bZIP)\]\((https?:\/\/[^)\s]+\.zip)\)/gi,
    (_, label) => {
      const title = exactlyOnce(label, /v\d+\.\d+\.\d+(?:-[a-z0-9.-]+)?/gi, tag, 'README ZIP label')
      return '[' + title + '](' + url + ')'
    }, 'README download link')
}

export function syncLock(text, pkg) {
  const lock = JSON.parse(text)
  if (lock.name !== pkg.name || lock.packages?.['']?.name !== pkg.name) throw new Error('Unexpected lockfile package')
  if (pkg.version === lock.version && pkg.version === lock.packages[''].version) return text
  lock.version = lock.packages[''].version = pkg.version
  return JSON.stringify(lock, null, 2) + '\n'
}

export function versionFiles(read, pkg, hasLock = true) {
  const { assembly } = releaseInfo(pkg)
  const items = []
  const generated = [
    '// Generated from package.json by npm run build.',
    'using System.Reflection;',
    '',
    '[assembly: AssemblyVersion("' + assembly + '")]',
    '[assembly: AssemblyFileVersion("' + assembly + '")]',
    '[assembly: AssemblyInformationalVersion("' + pkg.version + '")]',
    '',
    'namespace DshScreenKit',
    '{',
    '    internal static class PluginIdentity',
    '    {',
    '        public const string Id = "' + pkg.name + '";',
    '        public const string Version = "' + pkg.version + '";',
    '    }',
    '}',
    '',
  ].join('\n')
  items.push(['native/src/Generated/Version.g.cs', generated])
  const manifest = 'native/app.manifest'
  items.push([manifest, exactlyOnce(read(manifest), /<assemblyIdentity version="[^"]+" name="[^"]+"/g,
    '<assemblyIdentity version="' + assembly + '" name="' + pkg.name + '"', 'Windows assembly identity')])
  for (const file of ['README.md', 'README.zh.md']) items.push([file, syncGuide(read(file), pkg)])
  if (hasLock) items.push(['package-lock.json', syncLock(read('package-lock.json'), pkg)])
  return items
}
