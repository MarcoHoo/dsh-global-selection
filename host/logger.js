import { appendFileSync, existsSync, mkdirSync, renameSync, statSync } from 'node:fs'
import path from 'node:path'
import { PACKAGE_NAME, dataDirectory } from './config.js'
import { shortError } from '../logic.js'

const MAX_LOG_BYTES = 256 * 1024
export function describeError(error) {
  return shortError(error, 300)
}

export function makeLogger(ctx) {
  const LOG_DIR = dataDirectory()
  const LOG_FILE = path.join(LOG_DIR, 'host.log')
  function rotateLogIfNeeded() {
    try {
      if (existsSync(LOG_FILE) && statSync(LOG_FILE).size > MAX_LOG_BYTES) {
        renameSync(LOG_FILE, `${LOG_FILE}.1`)
      }
    } catch {
      // Logging must never take the plugin down.
    }
  }

  function writeHostLog(level, message) {
    const line = `${new Date().toISOString()} [${level}] ${message}\n`
    try {
      mkdirSync(LOG_DIR, { recursive: true })
      rotateLogIfNeeded()
      appendFileSync(LOG_FILE, line, 'utf8')
    } catch {
      // Best-effort diagnostics only.
    }
  }

  let logger
  try {
    logger = typeof ctx.logger === 'function' ? ctx.logger(PACKAGE_NAME) : ctx.logger
  } catch {
    logger = undefined
  }
  const call = (method, level, message) => {
    writeHostLog(level, message)
    try {
      if (logger && typeof logger[method] === 'function') logger[method](message)
    } catch {
      // The DSH logger is optional diagnostics.
    }
  }
  return {
    info: message => call('info', 'info', message),
    warn: message => call('warn', 'warn', message),
    error: message => call('error', 'error', message),
    debug: message => call('debug', 'debug', message),
  }
}
