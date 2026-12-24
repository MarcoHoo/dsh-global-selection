import { randomUUID } from 'node:crypto'
import { LEGACY_TARGETS } from '../../languages.js'
import { MAX_PROMPT_CHARS, MAX_TEXT_CHARS, TARGET_LANGUAGES, TIMEOUT_MS, friendlyError, routeLabel } from '../../logic.js'
import { PACKAGE_NAME } from '../config.js'
import { prepareTranslationCall, resolveRoute } from './ModelResolver.js'
import { resolveTarget, buildSystemPrompt } from './PromptBuilder.js'
import { StreamAccumulator } from './StreamAccumulator.js'
import { TranslationJob } from './TranslationJob.js'

// Callers supply text, a request ID, a target override and a result sink.
// There is no dependency on a foreground application or a particular UI.
export function createTranslationService(ctx, log) {
  const jobs = new Map()
  const cancel = (id, reason = 'cancelled') => {
    const job = jobs.get(id)
    if (!job) return
    jobs.delete(id)
    job.abort(reason)
  }
  const cancelAll = () => {
    for (const id of jobs.keys()) cancel(id, 'disconnected')
  }

  async function translate(request, settings, send, { patches = false } = {}) {
    const { id, targetLanguage, text } = request
    if (typeof id !== 'string' || !id || id.length > 200) return
    cancel(id, 'superseded')
    const fail = (errorKey, message) => send({ type: 'translation-error', id, errorKey, message })
    if (typeof text !== 'string' || !text.trim()) return fail('noText', '没有可翻译的文字。')
    if (text.length > MAX_TEXT_CHARS) return fail('tooLong', '选区过长，最多支持 ' + MAX_TEXT_CHARS + ' 个字符，请分段翻译。')
    if (settings.translatePrompt.length > MAX_PROMPT_CHARS) return fail('promptLong', '自定义翻译提示词过长，请缩短后再试。')

    const job = new TranslationJob(id, Object.freeze({ ...settings }), TIMEOUT_MS)
    jobs.set(id, job)
    const current = () => jobs.get(id) === job
    const emit = message => {
      if (current() && !job.signal.aborted) send({ ...message, id })
    }
    let stream
    try {
      const result = await job.run(async () => {
        const { signal, settings: snapshot } = job
        const choice = typeof targetLanguage === 'string' &&
          (TARGET_LANGUAGES.includes(targetLanguage) || Object.hasOwn(LEGACY_TARGETS, targetLanguage))
          ? targetLanguage : snapshot.targetLanguage
        const target = resolveTarget(choice, snapshot.uiLanguage)
        const status = { type: 'translation-status', phase: 'thinking', target: target.code, targetLabel: target.label }
        emit(status)
        const llm = ctx.get('llm')
        const route = await resolveRoute(ctx, snapshot, log, signal, llm)
        signal.throwIfAborted()
        const effort = snapshot.reasoningEffort === 'auto' ? '' : snapshot.reasoningEffort
        const call = await prepareTranslationCall(llm, route, effort, signal, log)
        signal.throwIfAborted()
        const label = routeLabel(route)
        emit({ ...status, route: label })
        stream = new StreamAccumulator(patches, delta => {
          if (job.state === 'preparing') log.debug('translation first text in ' + job.elapsed + 'ms')
          job.state = 'streaming'
          emit({ type: 'translation-delta', route: label, ...delta })
        }, signal)
        const options = {
          ...call.config,
          messages: [{ id: randomUUID(), role: 'user', content: [{ type: 'text', text }], source: { kind: PACKAGE_NAME } }],
          system: buildSystemPrompt(target.promptName, snapshot.translatePrompt),
          purpose: PACKAGE_NAME + '-translate',
          signal,
        }
        let reason
        for await (const chunk of call.stream(options)) {
          signal.throwIfAborted()
          // The initial status already says "thinking". Never retain, forward or log reasoning.
          if (chunk.type === 'finish') reason = chunk.reason
          else stream.accept(chunk)
        }
        signal.throwIfAborted()
        const final = stream.finish(reason)
        if (reason?.kind === 'max-tokens') log.warn('translation reached the output limit')
        return { type: 'translation-done', ...final, route: label, targetLabel: target.label }
      })
      if (!current() || job.signal.aborted) return
      job.state = 'done'
      emit(result)
      log.info('translation complete: chars=' + result.text.length + ' in ' + job.elapsed + 'ms')
    } catch (error) {
      if (!current()) return
      if (job.state === 'timeout') {
        log.warn('translation timeout after ' + job.elapsed + 'ms')
        fail('timeout', friendlyError(new Error('translation timed out')))
      } else if (!job.signal.aborted) {
        job.state = 'failed'
        friendlyError(error, (key, message) => {
          log.warn('translation failed: ' + key)
          fail(key, message)
        })
      }
    } finally {
      stream?.dispose()
      if (current()) jobs.delete(id)
    }
  }

  return { translate, cancel, cancelAll }
}
