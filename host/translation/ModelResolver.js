/**
 * Resolve the model route for an auxiliary translation call. An explicit
 * provider/model override wins; otherwise follow DSH's current default model,
 * with the first advertised provider/model as a last resort.
 */
export async function resolveRoute(ctx, settings, log, signal, llm = ctx.get('llm')) {
  if (llm === undefined) throw new Error('the model service is unavailable')

  let base
  try {
    base = ctx.get('agentDefaultModel')?.currentSelection?.()
  } catch (error) {
    log.debug('default model selection unavailable')
  }
  const provider = (settings.provider || base?.provider || '').trim()
  const model = (settings.model || base?.model || '').trim()
  if (provider && model) return { provider, model }

  if (typeof llm.listProviders === 'function') {
    let providers = []
    try {
      providers = llm.listProviders() ?? []
    } catch (error) {
      log.debug('provider listing unavailable')
    }
    for (const entry of providers) {
      signal?.throwIfAborted()
      const id = typeof entry === 'string' ? entry : entry?.id
      if (typeof id !== 'string' || id.length === 0) continue
      try {
        const models = await llm.listModels(id)
        signal?.throwIfAborted()
        const first = models?.[0]
        const modelId = typeof first === 'string' ? first : first?.id
        if (typeof modelId === 'string' && modelId.length > 0) return { provider: id, model: modelId }
      } catch (error) {
        signal?.throwIfAborted()
        log.debug('model listing unavailable')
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
export async function prepareTranslationCall(llm, route, explicitEffort, signal, log) {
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
    log.debug('reasoning off unavailable, using model defaults')
    return await llm.prepareCall({
      provider: route.provider,
      model: route.model,
    }, signal)
  }
}
