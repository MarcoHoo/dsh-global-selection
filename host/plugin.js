import { CAPABILITIES, PROTOCOL } from '../config/protocol.js'
import { helperConfig } from '../config/settings.js'
import { readSettings } from './config.js'
import { makeLogger } from './logger.js'
import { createHelperSupervisor } from './native/HelperSupervisor.js'
import { createHelperTransport } from './native/HelperTransport.js'
import { createMessageRouter } from './native/MessageRouter.js'
import { describePeer, negotiate } from './native/Protocol.js'
import { createHotkeyChannel } from './routes/HotkeyRoute.js'
import { createPolicyChannel } from './routes/CompatibilityRoute.js'
import { createTranslationService } from './translation/TranslationService.js'

export function createBridge(ctx, rawConfig, version) {
  let settings = readSettings(rawConfig)
  let lastConfig = JSON.stringify(helperConfig(settings))
  let peer = null
  const log = makeLogger(ctx)
  const translations = createTranslationService(ctx, log)
  const supervisor = createHelperSupervisor(() => transport.start(), log)
  const send = message => !peer?.blocked && transport.send(message)
  const hotkeys = createHotkeyChannel(send, () => supervisor.exhausted)
  const policy = createPolicyChannel(message => {
    if (message.action === 'listPrograms' && peer && !peer.supports('list-programs')) return false
    return send(message)
  })
  const release = () => {
    translations.cancelAll()
    hotkeys.reset()
    policy.reset()
  }
  const configure = () => {
    hotkeys.configure({ type: 'config', config: helperConfig(settings) })
    send({ type: 'translation-target', targetLanguage: settings.targetLanguage })
  }

  function ready(message) {
    if (peer !== null) return
    peer = negotiate(message, version)
    if (peer.blocked) {
      // A permanent protocol mismatch cannot be repaired by restarting.
      log.error('incompatible helper protocol, update the complete plugin bundle')
      stop()
      return
    }
    supervisor.ready()
    log.info('native helper ready (pid=' + (Number.isInteger(message.pid) ? message.pid : '?') +
      ', version=' + String(message.version ?? '?').slice(0, 32) + ', protocol=' + peer.protocol + ')')
    if (peer.mismatch) log.warn('helper compatibility mode, update the complete plugin bundle')
    configure()
  }

  const receive = createMessageRouter({
    ready, hotkeys, policy, log, cancel: translations.cancel,
    recording: active => transport.setRecording(active),
    translate: request => translations.translate(request, settings, send, {
      patches: peer?.supports('translation-patches') === true,
    }),
  })
  const transport = createHelperTransport({
    log, receive,
    connected() {
      peer = null
      hotkeys.configure({ type: 'init', version, protocol: PROTOCOL, capabilities: CAPABILITIES, config: helperConfig(settings) })
    },
    disconnected(detail) {
      peer = null
      release()
      supervisor.exited(detail)
    },
  })

  function refresh() {
    settings = readSettings(rawConfig)
    const next = JSON.stringify(helperConfig(settings))
    if (next !== lastConfig) {
      lastConfig = next
      log.info('config updated live')
      configure()
    }
  }
  function stop() {
    supervisor.stop()
    release()
    transport.stop()
  }
  return {
    hotkeyRoute: describePeer(hotkeys.route, () => peer, version, 'hotkeys'),
    policyRoute: describePeer(policy.route, () => peer, version, 'selection-policy'),
    start: transport.start, refresh, stop,
  }
}
