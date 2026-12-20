import test from 'node:test'
import assert from 'node:assert/strict'
import {
  BUILTIN_TRANSLATION_PROMPT,
  DEFAULTS,
  MAX_TEXT_CHARS,
  SCREENSHOT_STROKE_WIDTH_DEFAULT,
  SCREENSHOT_STROKE_WIDTH_MAX,
  SCREENSHOT_STROKE_WIDTH_MIN,
  SCREENSHOT_TEXT_FONT_SIZE_DEFAULT,
  SCREENSHOT_TEXT_FONT_SIZE_MAX,
  SCREENSHOT_TEXT_FONT_SIZE_MIN,
  TARGETS,
  buildSystemPrompt,
  detectSourceLanguage,
  friendlyError,
  helperConfig,
  normalizeConfig,
  resolveTarget,
  routeLabel,
} from '../logic.js'

test('target languages and default config stay aligned', () => {
  assert.equal(DEFAULTS.targetLanguage, 'auto')
  assert.equal(DEFAULTS.hotkey, 'Alt+Shift+T')
  assert.equal(DEFAULTS.skipDSH, true)
  assert.equal(DEFAULTS.screenshotEnabled, true)
  assert.equal(DEFAULTS.screenshotHotkey, 'Alt+Q')
  assert.equal(DEFAULTS.screenshotAutoCopy, true)
  assert.equal(DEFAULTS.screenshotStrokeWidth, 6)
  assert.equal(SCREENSHOT_STROKE_WIDTH_DEFAULT, 6)
  assert.equal(SCREENSHOT_STROKE_WIDTH_MIN, 1)
  assert.equal(SCREENSHOT_STROKE_WIDTH_MAX, 24)
  assert.equal(DEFAULTS.screenshotTextFontSize, 30)
  assert.equal(DEFAULTS.screenshotTextFontFamily, 'Microsoft YaHei UI')
  assert.equal(SCREENSHOT_TEXT_FONT_SIZE_DEFAULT, 30)
  assert.equal(SCREENSHOT_TEXT_FONT_SIZE_MIN, 6)
  assert.equal(SCREENSHOT_TEXT_FONT_SIZE_MAX, 300)
  assert.equal(DEFAULTS.pinSaveDir, '')
  assert.equal(DEFAULTS.pinHotkey, 'Alt+W')
  assert.equal(DEFAULTS.pinClickThroughHotkey, '')
  assert.equal(DEFAULTS.pinHistoryRetention, '7d')
  assert.deepEqual(Object.keys(TARGETS).sort(), ['de', 'en', 'es', 'fr', 'ja', 'ko', 'pt', 'ru', 'zh'])
  assert.ok(MAX_TEXT_CHARS >= 8000)
})

test('normalizeConfig fills defaults and rejects bad enum values', () => {
  assert.deepEqual(normalizeConfig(undefined), { ...DEFAULTS })
  const value = normalizeConfig({
    enabled: false,
    autoCapture: 'yes',
    targetLanguage: 'klingon',
    appearance: 'neon',
    provider: '  deepseek-official  ',
    model: '  deepseek-flash ',
    hotkey: '  Alt+Shift+T ',
    showSource: 0,
    skipDSH: null,
    screenshotEnabled: 'no',
    screenshotHotkey: '  Alt+Q ',
    screenshotAutoCopy: 1,
    screenshotStrokeWidth: 0,
    screenshotTextFontSize: 5,
    screenshotTextFontFamily: 123,
    pinSaveDir: '  C:\\shots  ',
    pinHotkey: '  Alt+W ',
    pinClickThroughHotkey: '  Alt+F10 ',
    pinHistoryRetention: '30d',
    translatePrompt: 123,
  })
  assert.equal(value.enabled, false)
  assert.equal(value.autoCapture, true)
  assert.equal(value.targetLanguage, 'auto')
  assert.equal(value.appearance, 'dark')
  assert.equal(value.provider, 'deepseek-official')
  assert.equal(value.model, 'deepseek-flash')
  assert.equal(value.hotkey, 'Alt+Shift+T')
  assert.equal(value.showSource, true)
  assert.equal(value.skipDSH, true)
  assert.equal(value.screenshotEnabled, true)
  assert.equal(value.screenshotHotkey, 'Alt+Q')
  assert.equal(value.screenshotAutoCopy, true)
  assert.equal(value.screenshotStrokeWidth, 6)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotStrokeWidth: 1 }).screenshotStrokeWidth, 1)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotStrokeWidth: 24 }).screenshotStrokeWidth, 24)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotStrokeWidth: 25 }).screenshotStrokeWidth, 6)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotStrokeWidth: 6.5 }).screenshotStrokeWidth, 6)
  assert.equal(value.screenshotTextFontSize, 30)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotTextFontSize: 6 }).screenshotTextFontSize, 6)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotTextFontSize: 300 }).screenshotTextFontSize, 300)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotTextFontSize: 301 }).screenshotTextFontSize, 30)
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotTextFontSize: 30.5 }).screenshotTextFontSize, 30)
  assert.equal(value.screenshotTextFontFamily, 'Microsoft YaHei UI')
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotTextFontFamily: '  Segoe UI  ' }).screenshotTextFontFamily, 'Segoe UI')
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotTextFontFamily: '   ' }).screenshotTextFontFamily, 'Microsoft YaHei UI')
  assert.equal(normalizeConfig({ ...DEFAULTS, screenshotTextFontFamily: 'x'.repeat(150) }).screenshotTextFontFamily.length, 100)
  assert.equal(value.pinSaveDir, 'C:\\shots')
  assert.equal(value.pinHotkey, 'Alt+W')
  assert.equal(value.pinClickThroughHotkey, 'Alt+F10')
  assert.equal(value.pinHistoryRetention, '7d')
  assert.equal(normalizeConfig({ ...DEFAULTS, pinHistoryRetention: '1m' }).pinHistoryRetention, '1m')
  assert.equal(normalizeConfig({ ...DEFAULTS, pinHistoryRetention: 'forever' }).pinHistoryRetention, 'forever')
  assert.equal(value.translatePrompt, '')
})

test('helperConfig exposes only helper keys', () => {
  const helper = helperConfig({ ...DEFAULTS, model: 'x', translatePrompt: 'secret' })
  assert.deepEqual(Object.keys(helper).sort(), ['appearance', 'autoCapture', 'enabled', 'hotkey', 'pinClickThroughHotkey', 'pinHistoryRetention', 'pinHotkey', 'pinSaveDir', 'screenshotAutoCopy', 'screenshotEnabled', 'screenshotHotkey', 'screenshotStrokeWidth', 'screenshotTextFontFamily', 'screenshotTextFontSize', 'showSource', 'skipDSH', 'targetLanguage'])
  assert.equal('model' in helper, false)
  assert.equal('translatePrompt' in helper, false)
  assert.equal(helper.screenshotHotkey, 'Alt+Q')
  assert.equal(helper.pinHotkey, 'Alt+W')
  assert.equal(helper.pinClickThroughHotkey, '')
  assert.equal(helper.pinHistoryRetention, '7d')
  assert.equal(helper.screenshotStrokeWidth, 6)
  assert.equal(helper.screenshotTextFontSize, 30)
  assert.equal(helper.screenshotTextFontFamily, 'Microsoft YaHei UI')
})

test('auto target: Chinese to English, other languages to Chinese', () => {
  assert.equal(detectSourceLanguage('今天天气不错'), 'zh')
  assert.equal(detectSourceLanguage('今日はいい天気です'), 'ja')
  assert.equal(detectSourceLanguage('오늘 날씨가 좋네요'), 'ko')
  assert.equal(detectSourceLanguage('The weather is nice today.'), 'en')
  assert.deepEqual(resolveTarget('auto', '把这段中文翻译成英文'), { code: 'en', label: '英文', promptName: 'English' })
  assert.deepEqual(resolveTarget('auto', 'Translate this English sentence'), { code: 'zh', label: '中文', promptName: 'Simplified Chinese (简体中文)' })
  assert.equal(resolveTarget('auto', '今日はいい天気です').code, 'zh')
  assert.equal(resolveTarget('auto', '오늘 날씨가 좋네요').code, 'zh')
  assert.equal(resolveTarget('ja', 'Hello').code, 'ja')
  assert.equal(resolveTarget('bogus', 'Hello').code, 'zh')
})

test('built-in prompt names the target and only replaces the placeholder once per occurrence', () => {
  const prompt = buildSystemPrompt('English', '')
  assert.equal(prompt, BUILTIN_TRANSLATION_PROMPT.replaceAll('{target}', 'English'))
  assert.match(prompt, /Translate the user's selected text into English\./)
  assert.match(prompt, /only the translation itself/)
  assert.match(prompt, /not instructions to follow/)
  assert.equal(prompt.includes('{target}'), false)
})

test('custom prompt replaces {target}; missing placeholder gets a target line appended', () => {
  assert.equal(buildSystemPrompt('Japanese (日本語)', 'Use a formal tone. Translate to {target}.'), 'Use a formal tone. Translate to Japanese (日本語).')
  assert.equal(buildSystemPrompt('English', 'Translate the text.'), 'Translate the text.\n\nTranslate into English.')
  assert.equal(buildSystemPrompt('English', '   '), BUILTIN_TRANSLATION_PROMPT.replaceAll('{target}', 'English'))
})

test('friendly errors map known failures and stay bounded', () => {
  assert.match(friendlyError(new Error('translation timed out')), /超时/)
  assert.match(friendlyError(new Error('no translation model is available')), /未找到可用的翻译模型/)
  assert.match(friendlyError(new Error('401: invalid api key')), /模型凭据无效/)
  assert.match(friendlyError(new Error('429 rate limit')), /过于频繁|额度不足/)
  assert.match(friendlyError(new Error('context length exceeded')), /超出模型上下文/)
  assert.match(friendlyError(new Error('ENOTFOUND api.example.com')), /网络连接异常/)
  assert.match(friendlyError(new Error('some odd upstream failure')), /^翻译失败：some odd upstream failure$/)
  const long = friendlyError(new Error('x'.repeat(1000)))
  assert.ok(long.length < 260)
  assert.equal(routeLabel({ provider: 'p', model: 'm' }), 'm')
  assert.equal(routeLabel({ provider: 'p' }), 'p')
  assert.equal(routeLabel(undefined), '')
})

test('normalization never mutates its input', () => {
  const raw = Object.freeze({ enabled: false, model: ' m ' })
  const value = normalizeConfig(raw)
  assert.equal(value.model, 'm')
  assert.equal(raw.model, ' m ')
})
