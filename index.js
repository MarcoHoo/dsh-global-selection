// DSH loads this module directly. Keep volatile field references scoped to each activation.
import { createConfigSchema } from './config/host-schema.js'
import { PACKAGE_NAME, PACKAGE_VERSION, dataDirectory } from './host/config.js'
import { createBridge } from './host/plugin.js'
import { resolveRoute, prepareTranslationCall } from './host/translation/ModelResolver.js'

export const name = PACKAGE_NAME
export const Config = createConfigSchema(dataDirectory())

export function apply(ctx, rawConfig) {
  const bridge = createBridge(ctx, rawConfig, PACKAGE_VERSION)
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
