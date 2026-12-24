/**
 * Pure configuration, language and prompt rules shared by the Host plugin.
 * Kept free of DSH imports so this file can be exercised with plain Node tests.
 */

import { SETTINGS } from './config/settings.js'

export const MAX_TEXT_CHARS = 8000
export const TIMEOUT_MS = 90_000

// Keep existing imports stable for host code and downstream tests.
export {
  DEFAULTS, TARGET_LANGUAGES, PIN_HISTORY_RETENTION_VALUES, RECORDING_QUALITY_VALUES,
  normalizeConfig, helperConfig,
} from './config/settings.js'
export const MAX_PROMPT_CHARS = SETTINGS.translatePrompt.maxLength
export const TOOLBAR_TIMEOUT_DEFAULT = SETTINGS.toolbarTimeoutSeconds.default
export const TOOLBAR_TIMEOUT_MAX = SETTINGS.toolbarTimeoutSeconds.max
export const SCREENSHOT_STROKE_WIDTH_MIN = SETTINGS.screenshotStrokeWidth.min
export const SCREENSHOT_STROKE_WIDTH_MAX = SETTINGS.screenshotStrokeWidth.max
export const SCREENSHOT_STROKE_WIDTH_DEFAULT = SETTINGS.screenshotStrokeWidth.default
export const SCREENSHOT_TEXT_FONT_SIZE_MIN = SETTINGS.screenshotTextFontSize.min
export const SCREENSHOT_TEXT_FONT_SIZE_MAX = SETTINGS.screenshotTextFontSize.max
export const SCREENSHOT_TEXT_FONT_SIZE_DEFAULT = SETTINGS.screenshotTextFontSize.default

export { TARGETS, resolveTarget, BUILTIN_TRANSLATION_PROMPT, buildSystemPrompt } from './host/translation/PromptBuilder.js'

function errorText(error) {
  if (error === null || error === undefined) return ''
  if (typeof error === 'string') return error
  if (typeof error === 'object') {
    const code = typeof error.code === 'string' ? `${error.code}: ` : ''
    const message = typeof error.message === 'string' ? error.message : ''
    return `${code}${message}`.trim()
  }
  return String(error)
}

export function shortError(error, limit = 220) {
  const oneLine = errorText(error).replace(/\s+/g, ' ').trim()
  if (oneLine.length === 0) return '未知错误'
  return oneLine.length > limit ? `${oneLine.slice(0, limit - 1)}…` : oneLine
}

/** Turn provider/network failures into short, actionable messages for the popup. */
export function friendlyError(error, localize = (_key, message) => message) {
  const raw = errorText(error)
  if (/timed? ?out|timeout|ETIMEDOUT/i.test(raw)) return localize('timeout', '翻译超时，请稍后重试。')
  if (/no translation model|no .*model is available|model service is unavailable|未配置模型/i.test(raw)) {
    return localize('noModel', '未找到可用的翻译模型，请先在 DSH 的模型设置中配置模型。')
  }
  if (/nothing to translate|empty/i.test(raw)) return localize('noText', '没有可翻译的文字。')
  if (/too long|exceeds|too many characters/i.test(raw)) {
    return localize('tooLong', `选区过长，最多支持 ${MAX_TEXT_CHARS} 个字符，请分段翻译。`)
  }
  if (/INVALID_API_KEY|invalid.*api.?key|unauthori[sz]ed|authentication|\b401\b|\b403\b/i.test(raw)) {
    return localize('credentials', '翻译失败：模型凭据无效或未配置，请检查 DSH 的模型设置。')
  }
  if (/\b429\b|rate.?limit|too many requests|quota|insufficient balance|余额/i.test(raw)) {
    return localize('rateLimit', '翻译失败：模型请求过于频繁或额度不足，请稍后重试。')
  }
  if (/context.*(length|window|limit)|too many tokens|maximum context/i.test(raw)) {
    return localize('context', '翻译失败：选中文字过长，超出模型上下文，请分段翻译。')
  }
  if (/model.*(not found|does not exist|unknown)|unknown model|invalid model/i.test(raw)) {
    return localize('modelUnavailable', '翻译失败：配置的翻译模型不可用，请检查模型名称。')
  }
  if (/network|fetch failed|ECONN|ENOTFOUND|socket|connection/i.test(raw)) {
    return localize('network', '翻译失败：网络连接异常，请检查网络或代理后重试。')
  }
  return localize('failed', `翻译失败：${shortError(error)}`)
}

/** Pick a short model label for the result-card footer. */
export function routeLabel(route) {
  if (!route || typeof route !== 'object') return ''
  if (typeof route.model === 'string' && route.model.length > 0) return route.model
  if (typeof route.provider === 'string') return route.provider
  return ''
}
