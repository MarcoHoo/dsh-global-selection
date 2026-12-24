import { spawn } from 'node:child_process'
import { existsSync } from 'node:fs'
import path from 'node:path'
import { createInterface } from 'node:readline'
import { fileURLToPath } from 'node:url'
import { PACKAGE_NAME } from '../config.js'
import { describeError } from '../logger.js'

const nativeDir = fileURLToPath(new URL('../../native/', import.meta.url))
const executable = path.join(nativeDir, PACKAGE_NAME + '.exe')
const iconPath = path.join(nativeDir, '..', 'icon.ico')

// Each binding owns exactly one child. Never forward a late line or exit
// from a previous child to its replacement.
export function createHelperTransport({ log, receive, connected, disconnected }) {
  let child = null
  let stopping = false
  let recording = false

  function send(message) {
    if (!child || child.exitCode !== null || child.killed) return false
    try {
      const input = child.stdin
      if (!input?.writable || input.destroyed) return false
      input.write(JSON.stringify(message) + '\n')
      return true
    } catch {
      log.debug('could not write to helper')
      return false
    }
  }

  function start() {
    if (stopping || child !== null) return
    if (!existsSync(executable)) {
      log.error('native helper missing, reinstall the complete plugin bundle')
      return
    }
    const args = []
    if (existsSync(iconPath)) args.push('--icon', iconPath)
    const dshExe = process.env.DSH_NODE_EXECUTABLE || process.execPath
    if (dshExe) args.push('--dsh-exe', dshExe)
    let current
    try {
      current = spawn(executable, args, {
        cwd: nativeDir, stdio: ['pipe', 'pipe', 'pipe'], windowsHide: true, env: { ...process.env },
      })
    } catch (error) {
      log.error('could not spawn native helper: ' + describeError(error))
      disconnected('spawn threw')
      return
    }
    child = current
    log.info('native helper spawned (pid=' + (current.pid ?? '?') + ')')
    current.stdin?.on('error', () => log.debug('helper stdin error'))
    current.stderr?.setEncoding('utf8')
    current.stderr?.on('data', () => log.warn('native helper reported a diagnostic on stderr'))
    current.stderr?.on('error', () => log.debug('helper stderr error'))
    if (current.stdout) {
      const lines = createInterface({ input: current.stdout, crlfDelay: Infinity })
      lines.on('error', () => log.warn('helper stdout error'))
      lines.on('line', line => {
        if (stopping || current !== child || !line.trim()) return
        try { receive(JSON.parse(line)) }
        catch { log.warn('ignored malformed helper message') }
      })
    }
    const gone = detail => {
      if (child !== current) return
      child = null
      recording = false
      if (stopping) log.info('native helper stopped (' + detail + ')')
      else disconnected(detail)
    }
    current.on('error', error => {
      log.error('native helper process error: ' + describeError(error))
      if (current.pid === undefined) gone('spawn error')
    })
    current.once('exit', (code, signal) => gone('code=' + code + ' signal=' + signal))
    connected()
  }

  function stop() {
    if (stopping) return
    stopping = true
    const current = child
    if (!current) return
    send({ type: 'shutdown' })
    try { current.stdin?.end() } catch { /* the process may have exited */ }
    // Allow the native history writers to drain before the kill fallback.
    const timer = setTimeout(() => {
      if (child === current && current.exitCode === null) {
        try { current.kill() } catch { /* already gone */ }
      }
    }, recording ? 18000 : 6500)
    timer.unref?.()
    log.info('native helper shutdown requested')
  }

  return { start, stop, send, setRecording(active) { recording = active } }
}
