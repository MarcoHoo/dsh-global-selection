// Shared by the Host and the settings page. Run npm run build:languages
// after editing this file or the dictionaries in i18n/.
export const UI_LANGUAGES = Object.freeze({
  "en-US": "English",
  "am": "አማርኛ",
  "ar": "العربية",
  "bg-BG": "Български",
  "bn-BD": "বাংলা",
  "bs-BA": "Bosanski",
  "ca-ES": "Català",
  "cs-CZ": "Čeština",
  "da-DK": "Dansk",
  "de-DE": "Deutsch",
  "el-GR": "Ελληνικά",
  "es-419": "Español (Latinoamérica)",
  "es-ES": "Español (España)",
  "et-EE": "Eesti",
  "fa": "فارسی",
  "fi-FI": "Suomi",
  "fr-CA": "Français (Canada)",
  "fr-FR": "Français (France)",
  "gu-IN": "ગુજરાતી",
  "hi-IN": "हिन्दी",
  "hi-Latn": "Hinglish",
  "hr-HR": "Hrvatski",
  "hu-HU": "Magyar",
  "hy-AM": "Հայերեն",
  "id-ID": "Bahasa Indonesia",
  "is-IS": "Íslenska",
  "it-IT": "Italiano",
  "ja-JP": "日本語",
  "ka-GE": "ქართული",
  "kk": "Қазақша",
  "kn-IN": "ಕನ್ನಡ",
  "ko-KR": "한국어",
  "lt": "Lietuvių",
  "lv-LV": "Latviešu",
  "mk-MK": "Македонски",
  "ml": "മലയാളം",
  "mn": "Монгол",
  "mr-IN": "मराठी",
  "ms-MY": "Bahasa Melayu",
  "my-MM": "မြန်မာ",
  "nb-NO": "Norsk bokmål",
  "nl-NL": "Nederlands",
  "pa": "ਪੰਜਾਬੀ",
  "pl-PL": "Polski",
  "pt-BR": "Português (Brasil)",
  "pt-PT": "Português (Portugal)",
  "ro-RO": "Română",
  "ru-RU": "Русский",
  "sk-SK": "Slovenčina",
  "sl-SI": "Slovenščina",
  "so-SO": "Soomaali",
  "sq-AL": "Shqip",
  "sr-RS": "Српски",
  "sv-SE": "Svenska",
  "sw-TZ": "Kiswahili",
  "ta-IN": "தமிழ்",
  "te-IN": "తెలుగు",
  "th-TH": "ไทย",
  "tl": "Filipino",
  "tr-TR": "Türkçe",
  "uk-UA": "Українська",
  "ur": "اردو",
  "vi-VN": "Tiếng Việt",
  "zh-CN": "简体中文",
  "zh-HK": "繁體中文（香港）",
  "zh-TW": "繁體中文（台灣）"
})

export function resolveUiLanguage(value, system = Intl.DateTimeFormat().resolvedOptions().locale) {
  if (typeof value === 'string' && Object.hasOwn(UI_LANGUAGES, value)) return value
  const tag = String(system || '').replaceAll('_', '-').toLowerCase()
  const [lang] = tag.split('-')
  const codes = Object.keys(UI_LANGUAGES)
  const exact = codes.find(code => code.toLowerCase() === tag)
  if (exact) return exact
  if (lang === 'zh') {
    if (/-hans\b/.test(tag)) return 'zh-CN'
    if (/-(hk|mo)\b/.test(tag)) return 'zh-HK'
    return /-(tw|hant)\b/.test(tag) ? 'zh-TW' : 'zh-CN'
  }
  if (lang === 'es') return /^es(?:-es)?$/.test(tag) ? 'es-ES' : 'es-419'
  if (lang === 'fr') return 'fr-FR'
  if (lang === 'no') return 'nb-NO'
  if (lang === 'fil') return 'tl'
  if (tag.startsWith('hi-latn-')) return 'hi-Latn'
  return codes.find(code => code.split('-')[0] === lang) || 'en-US'
}

// Older DSH profiles and saved translations used short target codes.
export const LEGACY_TARGETS = Object.freeze({
  zh: 'zh-CN', en: 'en-US', ja: 'ja-JP', ko: 'ko-KR', fr: 'fr-FR',
  de: 'de-DE', es: 'es-ES', ru: 'ru-RU', pt: 'pt-BR',
})

// Also match familiar short names and the previous Chinese target labels.
export const LANGUAGE_SEARCH_ALIASES = Object.freeze({
  'zh-CN': '简中 簡中 简体中文 簡體中文 中文简体 中文簡體',
  'zh-HK': '繁中 繁体中文 香港 繁體中文',
  'zh-TW': '繁中 繁体中文 台湾 繁體中文 台灣 臺灣',
  'en-US': '英文 美式英语 美式英語', 'ja-JP': '日文', 'ko-KR': '韩文 韓文',
  'fr-FR': '法文', 'fr-CA': '法文', 'de-DE': '德文',
  'es-ES': '西班牙文', 'es-419': '西班牙文', 'ru-RU': '俄文',
  'pt-BR': '葡萄牙文', 'pt-PT': '葡萄牙文', 'hi-Latn': 'Hindi Latin',
})

export function normalizeTargetLanguage(value) {
  if (typeof value !== 'string') return 'auto'
  if (Object.hasOwn(UI_LANGUAGES, value)) return value
  return Object.hasOwn(LEGACY_TARGETS, value) ? LEGACY_TARGETS[value] : 'auto'
}
