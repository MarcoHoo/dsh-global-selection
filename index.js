/**
 * Host half of the Translate, Screenshot & Record plugin.
 *
 * It owns the native helper process (global mouse selection, floating toolbar
 * and translation card) and bridges its translation requests to this DSH
 * profile's configured model. Selection text travels only between the local
 * helper and the model provider DSH is already configured to use.
 */

import { spawn } from 'node:child_process'
import { randomUUID } from 'node:crypto'
import { appendFileSync, existsSync, mkdirSync, renameSync, statSync } from 'node:fs'
import { homedir } from 'node:os'
import path from 'node:path'
import { createInterface } from 'node:readline'
import { fileURLToPath } from 'node:url'
import z from '@deepseek-ai/schemastery'
import { LEGACY_TARGETS, UI_LANGUAGES } from './languages.js'
import { createPolicyChannel } from './compatibility.js'
import { createHotkeyChannel } from './hotkeys.js'
import {
  DEFAULTS,
  MAX_PROMPT_CHARS,
  MAX_TEXT_CHARS,
  RECORDING_QUALITY_VALUES,
  TARGET_LANGUAGES,
  TIMEOUT_MS,
  TOOLBAR_TIMEOUT_DEFAULT,
  TOOLBAR_TIMEOUT_MAX,
  buildSystemPrompt,
  friendlyError,
  helperConfig,
  normalizeConfig,
  resolveTarget,
  routeLabel,
  shortError,
} from './logic.js'

const PACKAGE_NAME = 'dsh-screenkit'
const LOG_DIR = path.join(process.env.LOCALAPPDATA || path.join(homedir(), 'AppData', 'Local'), PACKAGE_NAME)
const LOG_FILE = path.join(LOG_DIR, 'host.log')
const MAX_LOG_BYTES = 256 * 1024
const MAX_RESTART_ATTEMPTS = 6
const HELPER_VERSION = '1.3.6'
// Match the native fallbacks and give desktopFiles.open absolute host paths.
const DEFAULT_PIN_SAVE_DIR = path.join(LOG_DIR, 'pin-history')
const DEFAULT_RECORDING_SAVE_DIR = path.join(LOG_DIR, 'Recordings')

export const name = PACKAGE_NAME

export const Config = z.object({
  uiLanguage: z.union(['auto', ...Object.keys(UI_LANGUAGES)]).default('auto').volatile(),
  enabled: z.boolean().default(true).volatile(),
  autoCapture: z.boolean().default(true).volatile(),
  toolbarTimeoutSeconds: z.number().min(0).max(TOOLBAR_TIMEOUT_MAX).step(1).default(TOOLBAR_TIMEOUT_DEFAULT).volatile(),
  hotkey: z.string().default(DEFAULTS.hotkey).volatile(),
  targetLanguage: z.union([...TARGET_LANGUAGES, ...Object.keys(LEGACY_TARGETS)]).default('auto').volatile(),
  appearance: z.union(['dark', 'light', 'system']).default('dark').volatile(),
  showSource: z.boolean().default(true).volatile(),
  skipDSH: z.boolean().default(true).volatile(),
  screenshotEnabled: z.boolean().default(true).volatile(),
  screenshotHotkey: z.string().default('Alt+Q').volatile(),
  screenshotAutoCopy: z.boolean().default(true).volatile(),
  screenshotStrokeWidth: z.number().min(1).max(24).step(1).default(6).volatile(),
  screenshotTextFontSize: z.number().min(6).max(300).step(1).default(30).volatile(),
  screenshotTextFontFamily: z.string().default('Microsoft YaHei UI').volatile(),
  pinSaveDir: z.string().default(DEFAULT_PIN_SAVE_DIR).volatile(),
  recordingHotkey: z.string().default(DEFAULTS.recordingHotkey).volatile(),
  recordingSaveDir: z.string().default(DEFAULT_RECORDING_SAVE_DIR).volatile(),
  recordingQuality: z.union([...RECORDING_QUALITY_VALUES]).default(DEFAULTS.recordingQuality).volatile(),
  pinHotkey: z.string().default('Alt+W').volatile(),
  pinClickThroughHotkey: z.string().default('').volatile(),
  pinHistoryRetention: z.union(['1d', '3d', '7d', '1m', 'forever']).default('7d').volatile(),
  provider: z.string().default('').volatile(),
  model: z.string().default('').volatile(),
  reasoningEffort: z.string().default('').volatile(),
  translatePrompt: z.string().default('').volatile(),
})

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

function describeError(error) {
  return shortError(error, 300)
}

function makeLogger(ctx) {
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

/**
 * Resolve the model route for an auxiliary translation call. An explicit
 * provider/model override wins; otherwise follow DSH's current default model,
 * with the first advertised provider/model as a last resort.
 */
async function resolveRoute(ctx, settings, log) {
  const llm = ctx.get('llm')
  if (llm === undefined) throw new Error('the model service is unavailable')

  let base
  try {
    base = ctx.get('agentDefaultModel')?.currentSelection?.()
  } catch (error) {
    log.debug(`default model selection unavailable: ${describeError(error)}`)
  }
  const provider = (settings.provider || base?.provider || '').trim()
  const model = (settings.model || base?.model || '').trim()
  if (provider && model) return { provider, model }

  if (typeof llm.listProviders === 'function') {
    let providers = []
    try {
      providers = llm.listProviders() ?? []
    } catch (error) {
      log.debug(`provider listing unavailable: ${describeError(error)}`)
    }
    for (const entry of providers) {
      const id = typeof entry === 'string' ? entry : entry?.id
      if (typeof id !== 'string' || id.length === 0) continue
      try {
        const models = await llm.listModels(id)
        const first = models?.[0]
        const modelId = typeof first === 'string' ? first : first?.id
        if (typeof modelId === 'string' && modelId.length > 0) return { provider: id, model: modelId }
      } catch (error) {
        log.debug(`could not list models for ${id}: ${describeError(error)}`)
      }
    }
  }

  throw new Error('no translation model is available')
}

/**
 * Prefer reasoning off for a short translation. If the route rejects that
 * control, fall back to the route's own default; an explicitly configured
 * effort never silently degrades.
 */
async function prepareTranslationCall(llm, route, explicitEffort, signal, log) {
  if (explicitEffort && explicitEffort.length > 0) {
    return await llm.prepareCall({
      provider: route.provider,
      model: route.model,
      reasoningEffort: explicitEffort,
    }, signal)
  }
  try {
    return await llm.prepareCall({
      provider: route.provider,
      model: route.model,
      reasoningEffort: 'off',
    }, signal)
  } catch (error) {
    signal.throwIfAborted()
    log.debug(`reasoning off unavailable for ${route.provider}/${route.model}: ${describeError(error)}`)
    return await llm.prepareCall({
      provider: route.provider,
      model: route.model,
    }, signal)
  }
}

/**
 * Start the helper supervisor for one plugin activation. Every resource is
 * owned by the returned disposer so config reload, disable and uninstall stop
 * the helper instead of leaving a stray tray icon or mouse hook behind.
 */
function createBridge(ctx, rawConfig) {
  /**
   * Every Config field is volatile, so the validated fields arrive as
   * `{ get() }` references and change in place without restarting this fiber.
   * Reading a fresh plain snapshot is the only state we keep.
   */
  const readConfig = () => {
    const source = rawConfig !== null && typeof rawConfig === 'object' ? rawConfig : {}
    const plain = {}
    for (const key of Object.keys(DEFAULTS)) {
      const field = source[key]
      plain[key] = field !== null && typeof field === 'object' && typeof field.get === 'function'
        ? field.get()
        : field
    }
    return normalizeConfig(plain)
  }
  let settings = readConfig()
  const log = makeLogger(ctx)
  const pluginDir = path.dirname(fileURLToPath(import.meta.url))
  const nativeDir = path.join(pluginDir, 'native')
  const executable = path.join(nativeDir, `${PACKAGE_NAME}.exe`)
  const iconPath = path.join(pluginDir, 'icon.ico')
  const dshExe = process.env.DSH_NODE_EXECUTABLE || process.execPath
  const jobs = new Map()
  let child = null
  let recordingActive = false
  let stopping = false
  let restartTimer = null
  let restartAttempts = 0
  let startedAt = 0
  let lastHelperConfigJson = JSON.stringify(helperConfig(settings))

  const writeToHelper = (message) => {
    const current = child
    if (current === null || current.exitCode !== null || current.killed) return false
    try {
      if (!current.stdin || current.stdin.destroyed || !current.stdin.writable) return false
      current.stdin.write(`${JSON.stringify(message)}\n`)
      return true
    } catch (error) {
      log.debug(`could not write to helper: ${describeError(error)}`)
      return false
    }
  }

  const hotkeys = createHotkeyChannel(writeToHelper)
  const policy = createPolicyChannel(writeToHelper)

  const abortAllJobs = (reason) => {
    for (const controller of jobs.values()) {
      try {
        controller.abort(new Error(reason))
      } catch {
        // Ignore an already-settled abort.
      }
    }
    jobs.clear()
  }

  const scheduleRestart = (detail) => {
    if (stopping || restartTimer !== null) return
    restartAttempts += 1
    if (restartAttempts > MAX_RESTART_ATTEMPTS) {
      log.error(`native helper exited repeatedly (${detail}); not restarting until the plugin is reloaded`)
      return
    }
    const delay = Math.min(400 * 2 ** (restartAttempts - 1), 5000)
    log.warn(`native helper is not running (${detail}); restarting in ${delay}ms (${restartAttempts}/${MAX_RESTART_ATTEMPTS})`)
    restartTimer = setTimeout(() => {
      restartTimer = null
      startHelper()
    }, delay)
    restartTimer.unref?.()
  }

  const sendError = (id, message, errorKey) => {
    writeToHelper({ type: 'translation-error', id, message, errorKey })
  }

  const handleTranslate = async (message) => {
    const id = typeof message.id === 'string' ? message.id : ''
    if (id.length === 0) return
    const text = typeof message.text === 'string' ? message.text : ''
    if (text.trim().length === 0) {
      sendError(id, '没有可翻译的文字。', 'noText')
      return
    }
    if (text.length > MAX_TEXT_CHARS) {
      sendError(id, `选区过长，最多支持 ${MAX_TEXT_CHARS} 个字符，请分段翻译。`, 'tooLong')
      return
    }
    if (settings.translatePrompt.length > MAX_PROMPT_CHARS) {
      sendError(id, '自定义翻译提示词过长，请缩短后再试。', 'promptLong')
      return
    }

    const previous = jobs.get(id)
    if (previous !== undefined) {
      try {
        previous.abort(new Error('superseded'))
      } catch {
        // Ignore.
      }
    }

    const controller = new AbortController()
    jobs.set(id, controller)
    const startedAtMs = Date.now()
    let timedOut = false
    let route
    const timer = setTimeout(() => {
      timedOut = true
      controller.abort(new Error('translation timed out'))
    }, TIMEOUT_MS)

    try {
      // The result card can override the target per translation (its language
      // dropdown is remembered by the helper for the rest of the session).
      // Invalid or absent overrides fall back to the configured default.
      const requestedTarget = typeof message.targetLanguage === 'string' &&
        (TARGET_LANGUAGES.includes(message.targetLanguage) || Object.hasOwn(LEGACY_TARGETS, message.targetLanguage))
        ? message.targetLanguage
        : settings.targetLanguage
      const target = resolveTarget(requestedTarget, settings.uiLanguage)
      writeToHelper({
        type: 'translation-status',
        id,
        phase: 'thinking',
        target: target.code,
        targetLabel: target.label,
      })

      const llm = ctx.get('llm')
      if (llm === undefined) throw new Error('the model service is unavailable')
      route = await resolveRoute(ctx, settings, log)
      controller.signal.throwIfAborted()
      log.info(`translate request ${id}: chars=${text.length} target=${target.code} choice=${requestedTarget} route=${route.provider}/${route.model}`)

      const effort = settings.reasoningEffort === 'auto' ? '' : settings.reasoningEffort
      const call = await prepareTranslationCall(llm, route, effort, controller.signal, log)
      writeToHelper({
        type: 'translation-status',
        id,
        phase: 'thinking',
        target: target.code,
        targetLabel: target.label,
        route: routeLabel(route),
      })

      const messages = [{
        id: randomUUID(),
        role: 'user',
        content: [{ type: 'text', text }],
        source: { kind: PACKAGE_NAME },
      }]
      const options = {
        ...call.config,
        messages,
        system: buildSystemPrompt(target.promptName, settings.translatePrompt),
        purpose: `${PACKAGE_NAME}-translate`,
        signal: controller.signal,
      }

      let accumulated = ''
      let reasoning = ''
      let failure
      let sentAccumulated = ''
      let lastSendAt = 0

      const pushText = (force = false) => {
        if (accumulated === sentAccumulated) return
        const now = Date.now()
        if (!force && now - lastSendAt < 30) return
        sentAccumulated = accumulated
        lastSendAt = now
        writeToHelper({ type: 'translation-delta', id, text: accumulated, route: routeLabel(route) })
      }

      for await (const chunk of call.stream(options)) {
        controller.signal.throwIfAborted()
        if (chunk.type === 'reasoning-delta') {
          if (reasoning.length === 0 && typeof chunk.text === 'string' && chunk.text.length > 0) {
            writeToHelper({ type: 'translation-status', id, phase: 'thinking', target: target.code, targetLabel: target.label, route: routeLabel(route) })
          }
          reasoning += chunk.text ?? ''
        } else if (chunk.type === 'block-end' && chunk.block?.type === 'reasoning') {
          reasoning = reasoning.length > 0 ? reasoning : (chunk.block.text ?? '')
        } else if (chunk.type === 'text-delta') {
          const delta = chunk.text ?? ''
          if (delta.length > 0) {
            accumulated += delta
            pushText()
          }
        } else if (chunk.type === 'block-end' && chunk.block?.type === 'text') {
          const full = chunk.block.text ?? ''
          if (full.length > 0 && accumulated.length === 0) {
            accumulated = full
            pushText(true)
          }
        } else if (chunk.type === 'finish') {
          failure = chunk.reason
        }
      }

      controller.signal.throwIfAborted()
      if (failure?.kind === 'error' || failure?.kind === 'aborted') {
        const failureCode = failure.failure?.code
        const failureMessage = failure.failure?.message
        throw new Error(failureCode === undefined
          ? (failureMessage === undefined ? 'translation failed' : failureMessage)
          : `${failureCode}: ${failureMessage ?? 'translation failed'}`)
      }
      const finalText = accumulated.trim()
      if (finalText.length === 0) {
        throw new Error(failure?.kind === 'max-tokens'
          ? 'the model ran out of output tokens before returning a translation'
          : 'the model returned no translation')
      }
      if (failure?.kind === 'max-tokens') {
        log.warn(`translation ${id} reached the output limit for ${route.provider}/${route.model}`)
      }
      pushText(true)
      writeToHelper({
        type: 'translation-done',
        id,
        text: finalText,
        route: routeLabel(route),
        targetLabel: target.label,
      })
      log.info(`translate done ${id}: chars=${finalText.length} in ${Date.now() - startedAtMs}ms`)
    } catch (error) {
      if (timedOut) {
        log.warn(`translate timeout ${id} after ${Date.now() - startedAtMs}ms`)
        sendError(id, friendlyError(new Error('translation timed out')), 'timeout')
      } else if (controller.signal.aborted) {
        log.info(`translate cancelled ${id}`)
      } else {
        log.warn(`translate failed ${id}: ${describeError(error)}`)
        friendlyError(error, (key, message) => sendError(id, message, key))
      }
    } finally {
      clearTimeout(timer)
      if (jobs.get(id) === controller) jobs.delete(id)
    }
  }

  const handleHelperMessage = (message) => {
    if (message === null || typeof message !== 'object') return
    switch (message.type) {
      case 'ready':
        restartAttempts = 0
        log.info(`native helper ready (pid=${Number.isInteger(message.pid) ? message.pid : '?'}, version=${typeof message.version === 'string' ? message.version : '?'})`)
        // Re-send settings once the helper's stdin reader is certainly alive.
        hotkeys.configure({ type: 'config', config: helperConfig(settings) })
        writeToHelper({ type: 'translation-target', targetLanguage: settings.targetLanguage })
        break
      case 'selection-policy':
        policy.receive(message)
        break
      case 'hotkey-status':
      case 'hotkey-captured':
        hotkeys.receive(message)
        break
      case 'translate':
        void handleTranslate(message)
        break
      case 'cancel':
        if (typeof message.id === 'string') {
          const controller = jobs.get(message.id)
          if (controller !== undefined) controller.abort(new Error('cancelled by user'))
        }
        break
      case 'log':
        if (typeof message.message === 'string') {
          const level = ['debug', 'info', 'warn', 'error'].includes(message.level) ? message.level : 'info'
          const call = log[level] ?? log.info
          call(`[helper] ${message.message.slice(0, 500)}`)
        }
        break
      case 'recording-state':
        // The native helper owns the file. Only its lifecycle crosses this pipe.
        recordingActive = message.state !== 'Finished'
        break
      case 'suspended':
        log.info(`helper suspended=${message.suspended === true}`)
        break
      default:
        log.debug(`ignored helper message type=${typeof message.type === 'string' ? message.type : '?'}`)
    }
  }

  const startHelper = () => {
    if (stopping || child !== null) return
    if (!existsSync(executable)) {
      log.error(`native helper missing at ${executable}; reinstall the plugin bundle`)
      return
    }
    const args = []
    if (existsSync(iconPath)) args.push('--icon', iconPath)
    if (typeof dshExe === 'string' && dshExe.length > 0) args.push('--dsh-exe', dshExe)
    let current
    try {
      current = spawn(executable, args, {
        cwd: nativeDir,
        stdio: ['pipe', 'pipe', 'pipe'],
        windowsHide: true,
        env: { ...process.env },
      })
    } catch (error) {
      log.error(`could not spawn native helper: ${describeError(error)}`)
      scheduleRestart('spawn threw')
      return
    }
    child = current
    startedAt = Date.now()
    log.info(`native helper spawned (pid=${current.pid ?? '?'})`)

    current.stdin?.on('error', (error) => {
      log.debug(`helper stdin error: ${describeError(error)}`)
    })
    current.stderr?.setEncoding('utf8')
    current.stderr?.on('data', (chunk) => {
      const text = String(chunk).trim()
      if (text.length > 0) log.warn(`helper stderr: ${text.slice(0, 1000)}`)
    })

    if (current.stdout) {
      const lines = createInterface({ input: current.stdout, crlfDelay: Infinity })
      lines.on('line', (line) => {
        if (child !== current) return
        const trimmed = line.trim()
        if (trimmed.length === 0) return
        try {
          handleHelperMessage(JSON.parse(trimmed))
        } catch (error) {
          log.warn(`ignored malformed helper line: ${describeError(error)}`)
        }
      })
    }

    let settled = false
    const onGone = (detail, code) => {
      if (settled) return
      settled = true
      if (child !== current) return
      child = null
      hotkeys.reset()
      policy.reset()
      recordingActive = false
      abortAllJobs('native helper stopped')
      if (stopping) {
        log.info(`native helper stopped (${detail})`)
        return
      }
      const ranFor = Date.now() - startedAt
      if (ranFor > 5000 && code === 0) restartAttempts = 0
      else if (ranFor > 5000) restartAttempts = 1
      scheduleRestart(detail)
    }

    current.on('error', (error) => {
      log.error(`native helper process error: ${describeError(error)}`)
      if (current.pid === undefined) onGone('spawn error', null)
    })
    current.on('exit', (code, signal) => {
      onGone(`code=${code ?? 'null'} signal=${signal ?? 'null'}`, code)
    })

    // Pipe is buffered until the helper starts reading. It may also be sent
    // again after "ready" to cover any startup-order edge.
    hotkeys.configure({ type: 'init', config: helperConfig(settings), version: HELPER_VERSION })
  }

  return {
    hotkeyRoute: hotkeys.route,
    policyRoute: policy.route,
    start() {
      startHelper()
    },
    /**
     * Called after any volatile settings update. Preferences reach the running
     * helper live; translation always reads the newest snapshot per request.
     */
    refresh() {
      settings = readConfig()
      const nextHelper = helperConfig(settings)
      const nextJson = JSON.stringify(nextHelper)
      if (nextJson !== lastHelperConfigJson) {
        lastHelperConfigJson = nextJson
        log.info('config updated live')
        hotkeys.configure({ type: 'config', config: nextHelper })
        writeToHelper({ type: 'translation-target', targetLanguage: settings.targetLanguage })
      }
    },
    stop() {
      if (stopping) return
      stopping = true
      hotkeys.reset()
      policy.reset()
      if (restartTimer !== null) {
        clearTimeout(restartTimer)
        restartTimer = null
      }
      abortAllJobs('plugin stopped')
      const current = child
      if (current === null) return
      try {
        if (current.stdin && !current.stdin.destroyed) {
          current.stdin.write(`${JSON.stringify({ type: 'shutdown' })}\n`)
          current.stdin.end()
        }
      } catch {
        // Fall through to termination below.
      }
      const killTimer = setTimeout(() => {
        if (child === current && current.exitCode === null) {
          try {
            current.kill()
          } catch {
            // Already gone.
          }
        }
      }, recordingActive ? 15000 : 600)
      killTimer.unref?.()
      log.info('native helper shutdown requested')
    },
  }
}

export function apply(ctx, rawConfig) {
  const bridge = createBridge(ctx, rawConfig)
  try {
    const namespaces = ctx.get('settings')?.describe?.({ redactSecrets: true })?.map(item => item.ns)
    if (Array.isArray(namespaces)) writeHostLog('debug', `settings namespaces: ${JSON.stringify(namespaces)}`)
  } catch (error) {
    writeHostLog('debug', `could not describe settings namespaces: ${describeError(error)}`)
  }
  ctx.effect(() => {
    bridge.start()
    return () => bridge.stop()
  }, `${PACKAGE_NAME}: native helper`)
  ctx.effect(() => ctx.on('loader/volatile-update', () => bridge.refresh()), `${PACKAGE_NAME}: live config`)
  ctx.inject?.(['connection'], scope => {
    if (!scope.connection.fetch?.register) return
    scope.effect(() => scope.connection.fetch.register(bridge.hotkeyRoute), `${PACKAGE_NAME}: hotkey status`)
    scope.effect(() => scope.connection.fetch.register(bridge.policyRoute), `${PACKAGE_NAME}: selection rules`)
  })
}

/** Test-only surface: not used by DSH and safe to ignore. */
export const __test__ = Object.freeze({ resolveRoute, prepareTranslationCall })
