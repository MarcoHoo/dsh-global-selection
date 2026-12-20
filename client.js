/**
 * Browser half of dsh-global-selection: the settings page rendered on this
 * bundle's detail page under Plugins. The native popup itself is a Windows
 * helper process; this module only edits the Host row's configuration.
 */
window.__ModuleLoader__.load({
  id: 'dsh-global-selection',
  factory(require) {
    const React = require('react')
    const h = React.createElement
    const { useCallback, useEffect, useRef, useState, useSyncExternalStore } = React

    const PACKAGE_NAME = 'dsh-global-selection'
    const ROW_ID = 'global-selection'
    const LOCALE_NS = 'global-selection'
    const MAX_PROMPT_LENGTH = 8000

    const DEFAULTS = {
      enabled: true,
      autoCapture: true,
      hotkey: 'Alt+Shift+T',
      targetLanguage: 'auto',
      appearance: 'dark',
      showSource: true,
      skipDSH: true,
      screenshotEnabled: true,
      screenshotHotkey: 'Alt+Q',
      screenshotAutoCopy: true,
      screenshotStrokeWidth: 6,
      screenshotTextFontSize: 30,
      screenshotTextFontFamily: 'Microsoft YaHei UI',
      pinSaveDir: '',
      pinHotkey: 'Alt+W',
      pinClickThroughHotkey: '',
      pinHistoryRetention: '7d',
      provider: '',
      model: '',
      reasoningEffort: '',
      translatePrompt: '',
    }

    const TARGET_VALUES = ['auto', 'zh', 'en', 'ja', 'ko', 'fr', 'de', 'es', 'ru', 'pt']
    const APPEARANCE_VALUES = ['dark', 'light', 'system']
    const PIN_HISTORY_RETENTION_VALUES = ['1d', '3d', '7d', '1m', 'forever']
    const SCREENSHOT_STROKE_WIDTH_MIN = 1
    const SCREENSHOT_STROKE_WIDTH_MAX = 24
    const SCREENSHOT_TEXT_FONT_SIZE_MIN = 6
    const SCREENSHOT_TEXT_FONT_SIZE_MAX = 300
    const SCREENSHOT_TEXT_FONT_FAMILIES = [
      "AcadEref",
      "Adobe Arabic",
      "Adobe Fan Heiti Std",
      "Adobe Gothic Std",
      "Adobe Hebrew",
      "Adobe Heiti Std",
      "Adobe Ming Std",
      "Adobe Myungjo Std",
      "Adobe Pi Std",
      "Adobe Song Std",
      "Adobe Thai",
      "Agency FB",
      "AIGDT",
      "Algerian",
      "Alibaba PuHuiTi",
      "AmdtSymbols",
      "AMGDT",
      "AMGDT_IV25",
      "AMGDT_IV50",
      "Arial",
      "Arial Rounded MT",
      "Arial Unicode MS",
      "Artifakt Element",
      "Artifakt Element Hair",
      "Bahnschrift",
      "BankGothic Lt BT",
      "BankGothic Md BT",
      "Baskerville Old Face",
      "Bauhaus 93",
      "Bell MT",
      "Berlin Sans FB",
      "Bernard MT",
      "Blackadder ITC",
      "Bodoni Bd BT",
      "Bodoni Bk BT",
      "Bodoni MT",
      "Bodoni MT Poster",
      "Book Antiqua",
      "Bookman Old Style",
      "Bookshelf Symbol 7",
      "Bradley Hand ITC",
      "Britannic",
      "Broadway",
      "Brush Script MT",
      "Calibri",
      "Californian FB",
      "Calisto MT",
      "Cambria",
      "Cambria Math",
      "Candara",
      "Cascadia Code",
      "Cascadia Mono",
      "Castellar",
      "Centaur",
      "CentSchbkCyrill BT",
      "Century",
      "Century Gothic",
      "Century Schoolbook",
      "Century725 Cn BT",
      "Century751 BT",
      "Century751 No2 BT",
      "Century751 SeBd BT",
      "Chiller",
      "CityBlueprint",
      "Clarendon Blk BT",
      "Clarendon BT",
      "Clarendon Lt BT",
      "Colonna MT",
      "Comic Sans MS",
      "CommercialPi BT",
      "CommercialScript BT",
      "Complex",
      "Consolas",
      "Constantia",
      "Cooper",
      "Copperplate Gothic",
      "Corbel",
      "CountryBlueprint",
      "Courier New",
      "Courier Std",
      "Curlz MT",
      "DejaVu Math TeX Gyre",
      "DengXian",
      "DeVinne Txt BT",
      "DFPSongW7-GB",
      "DFPYaSongW9-GB",
      "DFPYaSongW9-GB5",
      "DFSongW7-GB",
      "DFYaSongW9-GB",
      "DIALux Report Font",
      "Dubai",
      "Dutch801 Rm BT",
      "Dutch801 XBd BT",
      "Ebrima",
      "Edwardian Script ITC",
      "Elephant",
      "Embassy BT",
      "Engravers MT",
      "EngraversGothic BT",
      "Eras ITC",
      "EuroRoman",
      "Exotc350 Bd BT",
      "Exotc350 DmBd BT",
      "FangSong",
      "Felix Titling",
      "Footlight MT",
      "Forte",
      "Franklin Gothic",
      "Franklin Gothic Book",
      "Freehand521 BT",
      "Freestyle Script",
      "French Script MT",
      "Futura Bk BT",
      "Futura Md BT",
      "FZShuTi",
      "FZYaoTi",
      "Gabriola",
      "Gadugi",
      "Garamond",
      "GDT",
      "GDT_IV25",
      "GDT_IV50",
      "GENISO",
      "Geometr212 BkCn BT",
      "Geometr415 Blk BT",
      "Geometr706 BlkCn BT",
      "Georgia",
      "GeoSlab703 Md BT",
      "GeoSlab703 MdCn BT",
      "Gigi",
      "Gill Sans",
      "Gill Sans MT",
      "Global Monospace",
      "Global Sans Serif",
      "Global Serif",
      "Global User Interface",
      "Gloucester MT",
      "GothicE",
      "GothicG",
      "GothicI",
      "Goudy Old Style",
      "Goudy Stout",
      "GreekC",
      "GreekS",
      "Haettenschweiler",
      "Harlow Solid",
      "Harrington",
      "High Tower Text",
      "HoloLens MDL2 Assets",
      "Humanst521 BT",
      "Humanst521 Lt BT",
      "Humnst777 Blk BT",
      "Humnst777 BlkCn BT",
      "Humnst777 BT",
      "Humnst777 Cn BT",
      "Humnst777 Lt BT",
      "HuXiaoBo_KuHei",
      "HYSWLongFangSong",
      "Impact",
      "Imprint MT Shadow",
      "Informal Roman",
      "Ink Free",
      "ISOCP",
      "ISOCP2",
      "ISOCP3",
      "ISOCPEUR",
      "ISOCT",
      "ISOCT2",
      "ISOCT3",
      "ISOCTEUR",
      "Italic",
      "ItalicC",
      "ItalicT",
      "Javanese Text",
      "Jokerman",
      "Juice ITC",
      "KaiTi",
      "Kaufmann BT",
      "Kingsoft UE",
      "Kozuka Gothic Pr6N",
      "Kozuka Mincho Pr6N",
      "Kristen ITC",
      "Kunstler Script",
      "Leelawadee",
      "Leelawadee UI",
      "LiSu",
      "Lucida Bright",
      "Lucida Calligraphy",
      "Lucida Console",
      "Lucida Fax",
      "Lucida Handwriting",
      "Lucida Sans",
      "Lucida Sans Typewriter",
      "Lucida Sans Unicode",
      "Magneto",
      "Maiandra GD",
      "Malgun Gothic",
      "Marlett",
      "Matura MT Script Capitals",
      "MecSoft_Font-1",
      "Microsoft Himalaya",
      "Microsoft JhengHei",
      "Microsoft JhengHei UI",
      "Microsoft New Tai Lue",
      "Microsoft PhagsPa",
      "Microsoft Sans Serif",
      "Microsoft Tai Le",
      "Microsoft Uighur",
      "Microsoft YaHei",
      "Microsoft YaHei UI",
      "Microsoft Yi Baiti",
      "MingLiU_HKSCS-ExtB",
      "MingLiU-ExtB",
      "Minion Pro",
      "Mistral",
      "Modern No. 20",
      "Mongolian Baiti",
      "Monospac821 BT",
      "Monotxt",
      "Monotype Corsiva",
      "MS Gothic",
      "MS Outlook",
      "MS PGothic",
      "MS Reference Sans Serif",
      "MS Reference Specialty",
      "MS UI Gothic",
      "MT Extra",
      "MV Boli",
      "Myanmar Text",
      "Myriad CAD",
      "Myriad Pro",
      "News701 BT",
      "News706 BT",
      "NewsGoth BT",
      "NewsGoth Lt BT",
      "Niagara Engraved",
      "Niagara Solid",
      "Nirmala UI",
      "Noto Sans CJK JP",
      "NSimSun",
      "NX ANSI Symbols",
      "NX Constraints",
      "NX ISO Symbols",
      "NX Markers",
      "NX Sketch Relation Symbols",
      "OCR A",
      "OCR-A BT",
      "OCR-B 10 BT",
      "Old English Text MT",
      "OLF SimpleSansOC",
      "Onyx",
      "OPPOSans",
      "Palace Script MT",
      "Palatino Linotype",
      "PangMenZhengDao",
      "Pangmenzhengdaoqingsongti",
      "PanRoman",
      "Papyrus",
      "Parchment",
      "Perpetua",
      "Perpetua Titling MT",
      "Playbill",
      "PMingLiU-ExtB",
      "Poor Richard",
      "Pristina",
      "Proxy 1",
      "Proxy 2",
      "Proxy 3",
      "Proxy 4",
      "Proxy 5",
      "Proxy 6",
      "Proxy 7",
      "Proxy 8",
      "Proxy 9",
      "Rage",
      "Ravie",
      "Rockwell",
      "RomanC",
      "RomanD",
      "RomanS",
      "RomanT",
      "Romantic",
      "SansSerif",
      "SansSerif BoldOblique",
      "Schadow BT",
      "Script MT",
      "ScriptC",
      "ScriptS",
      "Segoe MDL2 Assets",
      "Segoe Print",
      "Segoe Script",
      "Segoe UI",
      "Segoe UI Emoji",
      "Segoe UI Historic",
      "Segoe UI Symbol",
      "Showcard Gothic",
      "SimHei",
      "Simplex",
      "SimSun",
      "SimSun-ExtB",
      "Sitka Banner",
      "Sitka Display",
      "Sitka Heading",
      "Sitka Small",
      "Sitka Subheading",
      "Sitka Text",
      "SJQY",
      "SLF-RHN Architect",
      "Snap ITC",
      "SolidWorks GDT",
      "Source Han Sans CN",
      "Square721 BT",
      "Square721 Cn BT",
      "STCaiyun",
      "Stencil",
      "STFangsong",
      "STHupo",
      "STKaiti",
      "STLiti",
      "STSong",
      "STXihei",
      "STXingkai",
      "STXinwei",
      "Stylus BT",
      "STZhongsong",
      "SuperFrench",
      "SWAstro",
      "SWComp",
      "SWGDT",
      "SWGothe",
      "SWGothg",
      "SWGothi",
      "SWGrekc",
      "SWGreks",
      "Swis721 BdCnOul BT Outline",
      "Swis721 BdOul BT",
      "Swis721 Blk BT",
      "Swis721 BlkCn BT",
      "Swis721 BlkEx BT",
      "Swis721 BlkOul BT",
      "Swis721 BT",
      "Swis721 Cn BT",
      "Swis721 Ex BT",
      "Swis721 Hv BT",
      "Swis721 Lt BT",
      "Swis721 LtCn BT",
      "Swis721 LtEx BT",
      "Swis721 WGL4 BT",
      "SWIsop1",
      "SWIsop2",
      "SWIsop3",
      "SWIsot1",
      "SWIsot2",
      "SWIsot3",
      "SWItal",
      "SWItalc",
      "SWItalt",
      "SWLink",
      "SWMap",
      "SWMath",
      "SWMeteo",
      "SWMono",
      "SWMusic",
      "SWRomnc",
      "SWRomnd",
      "SWRomns",
      "SWRomnt",
      "SWScrpc",
      "SWScrps",
      "SWSimp",
      "SWTxt",
      "Syastro",
      "Sylfaen",
      "Symap",
      "Symath",
      "Symbol",
      "Symeteo",
      "Symusic",
      "Tahoma",
      "Technic",
      "TechnicBold",
      "TechnicLite",
      "Tempus Sans ITC",
      "Times New Roman",
      "Trebuchet MS",
      "Tw Cen MT",
      "Txt",
      "TypoUpright BT",
      "UniversalMath1 BT",
      "Verdana",
      "Viner Hand ITC",
      "Vineta BT",
      "Vivaldi",
      "Vladimir Script",
      "Webdings",
      "Wide Latin",
      "Wingdings",
      "Wingdings 2",
      "Wingdings 3",
      "YouYuan",
      "Yu Gothic",
      "Yu Gothic UI",
      "yyb",
    ]
    const SCREENSHOT_TEXT_FONT_FAMILY_OPTIONS = SCREENSHOT_TEXT_FONT_FAMILIES.map((family) => ({ value: family, label: family }))

    const ZH = {
      heroTitle: '选中文字，即刻翻译或复制',
      heroDesc: '在任意 Windows 应用中选中文字，光标旁会出现「翻译」与「复制」。翻译直接使用 DSH 当前配置的模型，不占用对话上下文。',
      heroOn: '已开启',
      heroOff: '已关闭',
      groupSelectionTranslation: '划词翻译',
      groupScreenshot: '截图',
      advancedTitle: '高级设置',
      advancedDesc: '自定义翻译提示词、覆盖翻译模型',
      enabledLabel: '启用划词功能',
      enabledHint: '控制悬浮条与快捷键。关闭后它们立即停用，后台助手仍随 DSH 待命；要完全停用插件，请使用页面右上角的组件开关。',
      autoCaptureLabel: '选中后自动弹出',
      autoCaptureHint: '用鼠标拖动或双击选中文字后自动显示悬浮条；关闭后仍可用快捷键唤起。',
      hotkeyLabel: '唤起快捷键',
      hotkeyHint: '选中文字后按此组合键可手动唤起悬浮条；留空可关闭快捷键。示例：Alt+Shift+T。移出输入框或按 Enter 保存。',
      hotkeyInvalid: '快捷键格式无效：请使用 Ctrl / Alt / Shift / Win 加一个主键（或 F1–F24），例如 Alt+Shift+T。快捷键被其他程序占用时不会生效，详情见运行日志。',
      hotkeyPlaceholder: 'Alt+Shift+T',
      skipDSHLabel: '在 DSH 窗口内不弹出',
      skipDSHHint: 'DSH 自带的划词菜单已经提供翻译等操作；开启可避免两个弹窗重叠。关闭后 DSH 内也会显示本插件的悬浮条。',
      targetLabel: '翻译目标语言',
      targetHint: '自动：中文译为英文，其他语言译为中文。',
      showSourceLabel: '在译文中显示原文',
      showSourceHint: '译文卡片上方保留选中的原文，方便对照。',
      appearanceLabel: '弹窗外观',
      appearanceHint: '控制悬浮条与译文卡片的深浅样式；跟随系统会随 Windows 的应用模式切换。',
      promptLabel: '自定义翻译提示词',
      promptHint: '留空使用内置翻译提示词；{target} 会替换为目标语言。移出输入框或按 Ctrl+Enter 保存。',
      promptPlaceholder: '留空使用内置提示词。例如：把下面的内容翻译为 {target}，只输出译文。',
      providerLabel: '模型提供方',
      providerHint: '可选，与模型 ID 一起覆盖翻译模型；留空跟随 DSH 当前默认模型。',
      providerPlaceholder: '留空跟随 DSH',
      modelLabel: '模型 ID',
      modelHint: '可选，留空跟随 DSH 默认模型。例如 deepseek-flash。',
      modelPlaceholder: '例如 deepseek-flash',
      appearanceDark: '深色',
      appearanceLight: '浅色',
      appearanceSystem: '跟随系统',
      targetAuto: '自动判断',
      targetZh: '中文',
      targetEn: '英文',
      targetJa: '日文',
      targetKo: '韩文',
      targetFr: '法文',
      targetDe: '德文',
      targetEs: '西班牙文',
      targetRu: '俄文',
      targetPt: '葡萄牙文',
      loading: '正在读取设置…',
      unavailable: '当前 DSH 没有提供可编辑的插件设置。',
      saveFailed: '保存失败，请稍后重试。',
      readOnly: '当前配置为只读，无法在此修改。',
      footer: '更改会自动保存并立即生效，无需重启。翻译请求直接调用 DSH 模型，不会写入会话记录。运行日志位于 %LOCALAPPDATA%\\dsh-global-selection。',
      screenshotEnabledLabel: '启用截图与贴图功能',
      screenshotEnabledHint: '独立于划词功能：关闭划词不会影响截图。这里控制截图/贴图快捷键、贴图与托盘入口；关闭时现有贴图也会全部关闭。',
      screenshotHotkeyLabel: '截图快捷键',
      screenshotHotkeyHint: '按此快捷键进入区域截图；留空可关闭快捷键（仍可从托盘菜单选择「截图…」）。示例：Alt+Q。移出输入框或按 Enter 保存。',
      screenshotHotkeyPlaceholder: 'Alt+Q',
      screenshotAutoCopyLabel: '完成时自动复制到剪贴板',
      screenshotAutoCopyHint: '保存（Ctrl+S）或按 Enter 完成截图时，同时把 PNG 复制到剪贴板。',
      screenshotStrokeWidthLabel: '初始笔画粗细',
      screenshotStrokeWidthHint: '新开截图时的初始笔画粗细（1–24 px，默认 6 px）；形状、箭头、画笔等笔画以及马赛克颗粒、高斯模糊强度、橡皮擦粗细共用此初值。截图时仍可用滚轮、1/2、[ 或 ]、或样式面板调整，并同步更新本截图内所有马赛克/高斯模糊方框的强度。移出输入框或按 Enter 保存。',
      screenshotStrokeWidthPlaceholder: '6',
      screenshotStrokeWidthInvalid: '请输入 1–24 的整数像素值。',
      screenshotTextFontSizeLabel: '初始字体大小',
      screenshotTextFontSizeHint: '新输入文字时的初始字体大小（6–300 px，默认 30 px）。输入文字期间仍可从字号下拉临时调整本次字号。移出输入框或按 Enter 保存。',
      screenshotTextFontSizePlaceholder: '30',
      screenshotTextFontSizeInvalid: '请输入 6–300 的整数像素值。',
      screenshotTextFontFamilyLabel: '初始字体',
      screenshotTextFontFamilyHint: '新输入文字时的初始字体，从系统已安装的字体列表中选择。输入文字期间仍可在文字二级面板里临时切换字体；选中的字体若不可用会回退默认字体。',
      pinSaveDirLabel: '贴图默认保存路径',
      pinSaveDirHint: '成功截图会自动保存到这里，贴图的「另存为 PNG…」也默认从这里开始。默认路径为 %LOCALAPPDATA%\\dsh-global-selection\\pin-history；可直接修改为其他绝对路径。',
      pinSaveDirPlaceholder: '例如 D:\\Pins',
      pinSaveDirOpen: '打开文件夹',
      pinSaveDirOpening: '正在打开…',
      pinSaveDirEmpty: '保存路径不能为空。',
      pinSaveDirAbsolute: '请填写绝对路径，例如 D:\\Pins。',
      pinSaveDirOpenFailed: '无法打开该文件夹。请确认路径存在，并确认当前是本机桌面版 DSH。',
      pinHotkeyLabel: '贴图快捷键',
      pinHotkeyHint: '按此快捷键把剪贴板里的图片贴到屏幕上（示例：Alt+W）；留空可关闭快捷键（仍可从托盘菜单选择「从剪贴板贴图」）。移出输入框或按 Enter 保存。',
      pinHotkeyPlaceholder: 'Alt+W',
      pinClickThroughHotkeyLabel: '鼠标穿透切换快捷键（可选）',
      pinClickThroughHotkeyHint: '光标位于贴图上时按此键切换它的鼠标穿透；没有贴图时取消全部穿透。留空表示不设置（托盘菜单「取消全部贴图的鼠标穿透」始终可用）。',
      pinClickThroughHotkeyPlaceholder: '留空 = 不设置',
      pinHistoryRetentionLabel: '贴图历史保留时间',
      pinHistoryRetentionHint: '成功截图会自动保存到上方「贴图默认保存路径」；超过这里所选时间的截图会自动清理；「永久」不自动清理。',
      pinHistoryRetention1d: '1 天',
      pinHistoryRetention3d: '3 天',
      pinHistoryRetention7d: '7 天',
      pinHistoryRetention1m: '一个月',
      pinHistoryRetentionForever: '永久',
      pinHistoryShortenTitle: '缩短截图保留时间？',
      pinHistoryShortenMessage: '切换为更短的保留时间后，会立即删除超出新时限的截图历史，且不会进入回收站。',
      pinHistoryShortenTargetPrefix: '新的保留时间：',
      pinHistoryShortenCancel: '取消',
      pinHistoryShortenConfirm: '确认并切换',
    }

    const EN = {
      heroTitle: 'Select text, then translate or copy',
      heroDesc: 'Select text in any Windows app and a floating toolbar appears beside the cursor with 翻译 (Translate) and 复制 (Copy). Translation calls the model DSH is already configured to use and does not consume conversation context.',
      heroOn: 'On',
      heroOff: 'Off',
      groupSelectionTranslation: 'Selection translation',
      groupScreenshot: 'Screenshot',
      advancedTitle: 'Advanced settings',
      advancedDesc: 'Custom translation prompt and model override',
      enabledLabel: 'Enable selection actions',
      enabledHint: 'Controls the toolbar and hotkey. Turning this off stops them immediately while the helper stays ready with DSH. To stop the plugin completely, use the component switch at the top right of this page.',
      autoCaptureLabel: 'Show after selecting',
      autoCaptureHint: 'Automatically show the toolbar after a mouse drag or double-click selection. The hotkey still works when this is off.',
      hotkeyLabel: 'Capture hotkey',
      hotkeyHint: 'Press this chord after selecting text to show the toolbar manually. Leave empty to disable. Example: Alt+Shift+T. Leave the field or press Enter to save.',
      hotkeyInvalid: 'Invalid hotkey: use Ctrl / Alt / Shift / Win plus one key (or an F1–F24 key), for example Alt+Shift+T. A chord already taken by another program will not register; see the runtime log for details.',
      hotkeyPlaceholder: 'Alt+Shift+T',
      skipDSHLabel: 'Skip DSH windows',
      skipDSHHint: 'DSH already provides its own selection menu; keeping this on avoids overlapping popups. Turn it off to use this popup inside DSH too.',
      targetLabel: 'Target language',
      targetHint: 'Auto: Chinese becomes English and other languages become Chinese.',
      showSourceLabel: 'Show source text in results',
      showSourceHint: 'Keep the selected text above the translation for comparison.',
      appearanceLabel: 'Popup appearance',
      appearanceHint: 'Controls the dark/light style of the toolbar and result card. System follows the Windows app theme.',
      promptLabel: 'Custom translation prompt',
      promptHint: 'Leave empty to use the built-in prompt. {target} is replaced with the target language. Leave the field or press Ctrl+Enter to save.',
      promptPlaceholder: 'Empty uses the built-in prompt. Example: Translate the following into {target} and output only the translation.',
      providerLabel: 'Model provider',
      providerHint: 'Optional. Together with the model ID, overrides the translation model. Empty follows the DSH default.',
      providerPlaceholder: 'Follow DSH',
      modelLabel: 'Model ID',
      modelHint: 'Optional. Empty follows the default DSH model. Example: deepseek-flash.',
      modelPlaceholder: 'e.g. deepseek-flash',
      appearanceDark: 'Dark',
      appearanceLight: 'Light',
      appearanceSystem: 'System',
      targetAuto: 'Auto',
      targetZh: 'Chinese',
      targetEn: 'English',
      targetJa: 'Japanese',
      targetKo: 'Korean',
      targetFr: 'French',
      targetDe: 'German',
      targetEs: 'Spanish',
      targetRu: 'Russian',
      targetPt: 'Portuguese',
      loading: 'Loading settings…',
      unavailable: 'This DSH deployment does not expose editable settings for the plugin.',
      saveFailed: 'Could not save. Please try again.',
      readOnly: 'Configuration is read-only here.',
      footer: 'Changes save automatically and apply immediately without a restart. Translation calls the DSH model directly and is not written into conversation history. Logs live in %LOCALAPPDATA%\\dsh-global-selection.',
      screenshotEnabledLabel: 'Enable screenshots and pinning',
      screenshotEnabledHint: 'Independent of selection actions: turning selection off does not disable screenshots. Also gates pinning, both screenshot/pin hotkeys and tray entries; turning it off closes all pins.',
      screenshotHotkeyLabel: 'Screenshot hotkey',
      screenshotHotkeyHint: 'Press this chord to start a region screenshot. Leave empty to disable the global hotkey (the tray menu still works). Example: Alt+Q. Leave the field or press Enter to save.',
      screenshotHotkeyPlaceholder: 'Alt+Q',
      screenshotAutoCopyLabel: 'Copy to clipboard on completion',
      screenshotAutoCopyHint: 'Also copies the PNG when you save (Ctrl+S) or complete with Enter.',
      screenshotStrokeWidthLabel: 'Initial stroke width',
      screenshotStrokeWidthHint: 'Initial stroke width for a new screenshot (1–24 px, default 6 px). Shapes, arrows, pencil, marker and text strokes, plus mosaic grain, Gaussian blur strength and eraser width share this starting value. Inside a screenshot the wheel, 1/2, [ ], or the style panel adjust it; changes apply only to the currently active (handle-bearing) mosaic/blur box, while older boxes keep their own strength. Leave the field or press Enter to save.',
      screenshotStrokeWidthPlaceholder: '6',
      screenshotStrokeWidthInvalid: 'Enter a whole number from 1 to 24 px.',
      screenshotTextFontSizeLabel: 'Initial text font size',
      screenshotTextFontSizeHint: 'Initial font size for new text (6–300 px, default 30 px). You can still change the size for the current text from the font-size dropdown. Leave the field or press Enter to save.',
      screenshotTextFontSizePlaceholder: '30',
      screenshotTextFontSizeInvalid: 'Enter a whole number from 6 to 300 px.',
      screenshotTextFontFamilyLabel: 'Initial font',
      screenshotTextFontFamilyHint: 'Initial font for new text. Pick any installed system font; while typing you can still switch fonts temporarily in the text style panel. Unavailable fonts fall back to the default.',
      pinSaveDirLabel: 'Pin default save path',
      pinSaveDirHint: 'Successful screenshots are saved here automatically, and “Save pin as PNG…” starts here by default. The default is %LOCALAPPDATA%\\dsh-global-selection\\pin-history; change it to another absolute path if you like.',
      pinSaveDirPlaceholder: 'For example D:\\Pins',
      pinSaveDirOpen: 'Open folder',
      pinSaveDirOpening: 'Opening…',
      pinSaveDirEmpty: 'The save path cannot be empty.',
      pinSaveDirAbsolute: 'Enter an absolute path, for example D:\\Pins.',
      pinSaveDirOpenFailed: 'Could not open this folder. Check that it exists and that you are using the local desktop DSH app.',
      pinHotkeyLabel: 'Pin hotkey',
      pinHotkeyHint: 'Press this chord to pin the clipboard image to the screen (example: Alt+W). Leave empty to disable the hotkey (the tray menu still works). Leave the field or press Enter to save.',
      pinHotkeyPlaceholder: 'Alt+W',
      pinClickThroughHotkeyLabel: 'Click-through toggle hotkey (optional)',
      pinClickThroughHotkeyHint: 'With the cursor over a pin, press this chord to toggle its click-through; with no pin under the cursor, it turns click-through off for all pins. Leave empty for no hotkey (the tray menu item “Cancel all pin click-through” always works).',
      pinClickThroughHotkeyPlaceholder: 'Empty = unset',
      pinHistoryRetentionLabel: 'Pin history retention',
      pinHistoryRetentionHint: 'Successful screenshots are saved to the Pin default save path above. Screenshots older than the selected period are deleted automatically; Forever disables cleanup.',
      pinHistoryRetention1d: '1 day',
      pinHistoryRetention3d: '3 days',
      pinHistoryRetention7d: '7 days',
      pinHistoryRetention1m: 'One month',
      pinHistoryRetentionForever: 'Forever',
      pinHistoryShortenTitle: 'Shorten screenshot retention?',
      pinHistoryShortenMessage: 'Switching to a shorter retention period immediately deletes screenshot history older than the new limit. Deleted files do not go to the Recycle Bin.',
      pinHistoryShortenTargetPrefix: 'New retention: ',
      pinHistoryShortenCancel: 'Cancel',
      pinHistoryShortenConfirm: 'Confirm and switch',
    }

    const CSS = `
.dgs-root {
  width: 100%;
  max-width: 780px;
  min-width: 0;
  margin: 0 auto;
  box-sizing: border-box;
  color: var(--dsw-alias-label-primary);
  font-size: 13px;
  line-height: 1.55;
  text-align: left;
}
.dgs-root *, .dgs-root *::before, .dgs-root *::after { box-sizing: border-box; }
.dgs-hero {
  display: flex;
  align-items: center;
  gap: 14px;
  padding: 16px 18px;
  border: 0.5px solid var(--dsw-alias-border-l1);
  border-radius: 16px;
  background:
    radial-gradient(120% 160% at 0% 0%, color-mix(in srgb, var(--dsw-alias-brand-primary) 15%, transparent), transparent 62%),
    var(--dsw-alias-bg-layer-1);
}
.dgs-heroIcon {
  flex: 0 0 auto;
  width: 44px;
  height: 44px;
  display: grid;
  place-items: center;
  border-radius: 13px;
  border: 0.5px solid color-mix(in srgb, var(--dsw-alias-brand-primary) 38%, transparent);
  background: color-mix(in srgb, var(--dsw-alias-brand-primary) 12%, var(--dsw-alias-bg-base));
}
.dgs-heroText { min-width: 0; flex: 1 1 280px; }
.dgs-heroTitle {
  margin: 0 0 3px;
  font-size: 16px;
  line-height: 24px;
  font-weight: 600;
  letter-spacing: 0.005em;
  color: var(--dsw-alias-label-primary);
}
.dgs-heroDesc {
  margin: 0;
  max-width: 610px;
  color: var(--dsw-alias-label-secondary);
  font-size: 12.5px;
  line-height: 20px;
}
.dgs-status {
  flex: 0 0 auto;
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 4px 10px;
  border: 0.5px solid var(--dsw-alias-border-l1);
  border-radius: 999px;
  background: var(--dsw-alias-bg-base);
  color: var(--dsw-alias-label-secondary);
  font-size: 12px;
  line-height: 18px;
  font-weight: 500;
  white-space: nowrap;
}
.dgs-status.is-on {
  color: var(--dsw-alias-state-success-primary);
  border-color: color-mix(in srgb, var(--dsw-alias-state-success-primary) 28%, transparent);
  background: color-mix(in srgb, var(--dsw-alias-state-success-primary) 9%, var(--dsw-alias-bg-base));
}
.dgs-statusDot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: currentColor;
}
.dgs-group { margin-top: 22px; }
.dgs-groupTitle {
  margin: 0 0 8px 3px;
  color: var(--dsw-alias-label-secondary);
  font-size: 12px;
  line-height: 18px;
  font-weight: 500;
  letter-spacing: 0.02em;
}
.dgs-card {
  padding: 0 16px;
  border: 0.5px solid var(--dsw-alias-border-l1);
  border-radius: 14px;
  background: var(--dsw-alias-bg-layer-1);
  overflow: hidden;
}
.dgs-row {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 8px 22px;
  padding: 14px 0;
  border-bottom: 0.5px solid var(--dsw-alias-border-l1);
}
.dgs-row:last-child { border-bottom: none; }
.dgs-row.is-stacked { align-items: stretch; flex-direction: column; gap: 10px; }
.dgs-rowText { flex: 1 1 250px; min-width: 0; }
.dgs-row.is-stacked .dgs-rowText { flex: 0 0 auto; }
.dgs-label {
  color: var(--dsw-alias-label-primary);
  font-size: 13px;
  line-height: 20px;
  font-weight: 500;
}
.dgs-hint {
  margin-top: 3px;
  color: var(--dsw-alias-label-secondary);
  font-size: 12px;
  line-height: 18px;
  overflow-wrap: anywhere;
}
.dgs-control {
  flex: 0 0 auto;
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: flex-end;
  gap: 8px;
  max-width: 100%;
}
.dgs-switch {
  position: relative;
  flex: 0 0 auto;
  width: 36px;
  height: 20px;
  padding: 2px;
  margin: 0;
  border: 0;
  border-radius: 999px;
  background: var(--dsw-alias-border-l2);
  cursor: pointer;
  transition: background 140ms ease;
}
.dgs-switch[aria-checked='true'] { background: var(--dsw-alias-brand-primary); }
.dgs-switch:disabled { cursor: default; opacity: 0.5; }
.dgs-switch::before {
  content: '';
  position: absolute;
  inset: -11px -8px;
  border-radius: 999px;
}
.dgs-switch:focus-visible { outline: 2px solid var(--dsw-alias-brand-primary); outline-offset: 2px; }
.dgs-thumb {
  display: block;
  width: 16px;
  height: 16px;
  border-radius: 50%;
  background: var(--dsw-alias-bg-base);
  box-shadow: 0 1px 2px rgba(0, 0, 0, 0.28);
  transition: transform 140ms ease;
}
.dgs-switch[aria-checked='true'] .dgs-thumb { transform: translateX(16px); }
.dgs-input, .dgs-select, .dgs-textarea {
  color: var(--dsw-alias-label-primary);
  background: var(--dsw-alias-bg-base);
  border: 0.5px solid var(--dsw-alias-border-l2);
  border-radius: 9px;
  font: inherit;
  font-size: 13px;
  line-height: 20px;
  transition: border-color 120ms ease, box-shadow 120ms ease;
}
.dgs-input:hover, .dgs-select:hover, .dgs-textarea:hover { border-color: var(--dsw-alias-border-l1); }
.dgs-input:focus, .dgs-select:focus, .dgs-textarea:focus {
  outline: none;
  border-color: var(--dsw-alias-brand-primary);
  box-shadow: 0 0 0 2px color-mix(in srgb, var(--dsw-alias-brand-primary) 20%, transparent);
}
.dgs-input:disabled, .dgs-select:disabled, .dgs-textarea:disabled { cursor: default; opacity: 0.55; }
.dgs-input {
  height: 32px;
  width: 190px;
  max-width: 100%;
  padding: 0 10px;
}
.dgs-input.is-short { width: 132px; }
.dgs-input.is-model { width: 220px; }
.dgs-input.is-path { width: 260px; }
.dgs-input.is-number { width: 96px; text-align: right; }
.dgs-input::placeholder, .dgs-textarea::placeholder { color: var(--dsw-alias-label-secondary); opacity: 0.72; }
.dgs-openDir {
  flex: 0 0 auto;
  height: 32px;
  padding: 0 12px;
  border: 0.5px solid var(--dsw-alias-border-l2);
  border-radius: 9px;
  background: transparent;
  color: var(--dsw-alias-label-primary);
  font: inherit;
  font-size: 12.5px;
  line-height: 30px;
  white-space: nowrap;
  cursor: pointer;
  transition: border-color 120ms ease, color 120ms ease, background 120ms ease;
}
.dgs-openDir:hover:not(:disabled) { border-color: var(--dsw-alias-brand-primary); color: var(--dsw-alias-brand-primary); background: var(--dsw-alias-bg-overlay); }
.dgs-openDir:focus-visible { outline: 2px solid var(--dsw-alias-brand-primary); outline-offset: 2px; }
.dgs-openDir:disabled { cursor: default; opacity: 0.55; }
.dgs-selectWrap { position: relative; display: inline-flex; align-items: center; max-width: 100%; }
.dgs-select {
  appearance: none;
  -webkit-appearance: none;
  height: 32px;
  min-width: 148px;
  padding: 0 30px 0 11px;
  cursor: pointer;
}
.dgs-select option { color: var(--dsw-alias-label-primary); background: var(--dsw-alias-bg-overlay); }
.dgs-chevron {
  position: absolute;
  right: 10px;
  width: 12px;
  height: 12px;
  display: inline-flex;
  pointer-events: none;
  color: var(--dsw-alias-label-secondary);
}
.dgs-segmented {
  display: inline-flex;
  align-items: center;
  gap: 2px;
  max-width: 100%;
  padding: 2px;
  border: 0.5px solid var(--dsw-alias-border-l1);
  border-radius: 10px;
  background: var(--dsw-alias-bg-base);
}
.dgs-segment {
  height: 26px;
  padding: 0 11px;
  border: 0;
  border-radius: 8px;
  background: transparent;
  color: var(--dsw-alias-label-secondary);
  font: inherit;
  font-size: 12px;
  line-height: 26px;
  white-space: nowrap;
  cursor: pointer;
  transition: color 120ms ease, background 120ms ease;
}
.dgs-segment:hover:not(:disabled) { color: var(--dsw-alias-label-primary); }
.dgs-segment[aria-pressed='true'] {
  color: var(--dsw-alias-label-primary);
  background: var(--dsw-alias-bg-overlay);
  box-shadow: 0 0.5px 1.5px rgba(0, 0, 0, 0.22);
  font-weight: 500;
}
.dgs-segment:focus-visible { outline: 2px solid var(--dsw-alias-brand-primary); outline-offset: 1px; }
.dgs-segment:disabled { cursor: default; opacity: 0.55; }
.dgs-advanced { margin-top: 22px; }
.dgs-group > .dgs-advanced { margin-top: 12px; }
.dgs-advanced > summary {
  display: flex;
  align-items: center;
  gap: 9px;
  padding: 11px 14px;
  list-style: none;
  border: 0.5px solid var(--dsw-alias-border-l1);
  border-radius: 12px;
  background: var(--dsw-alias-bg-layer-1);
  color: var(--dsw-alias-label-secondary);
  font-size: 12.5px;
  line-height: 20px;
  cursor: pointer;
  user-select: none;
}
.dgs-advanced > summary::-webkit-details-marker { display: none; }
.dgs-advanced > summary:hover { color: var(--dsw-alias-label-primary); border-color: var(--dsw-alias-border-l2); }
.dgs-advanced > summary:focus-visible { outline: 2px solid var(--dsw-alias-brand-primary); outline-offset: 2px; }
.dgs-advanced[open] > summary {
  color: var(--dsw-alias-label-primary);
  border-radius: 12px 12px 0 0;
  border-bottom-color: transparent;
}
.dgs-advancedArrow {
  display: inline-flex;
  width: 14px;
  height: 14px;
  transition: transform 140ms ease;
}
.dgs-advanced[open] .dgs-advancedArrow { transform: rotate(90deg); }
.dgs-advancedTitle { font-weight: 500; color: var(--dsw-alias-label-primary); }
.dgs-advancedDesc { color: var(--dsw-alias-label-secondary); }
.dgs-advancedBody {
  padding: 0 16px;
  border: 0.5px solid var(--dsw-alias-border-l1);
  border-top: none;
  border-radius: 0 0 12px 12px;
  background: var(--dsw-alias-bg-layer-1);
}
.dgs-field { width: 100%; display: flex; flex-direction: column; gap: 8px; }
.dgs-textarea {
  display: block;
  width: 100%;
  min-height: 96px;
  padding: 10px 12px;
  resize: vertical;
  line-height: 1.6;
}
.dgs-pair { display: flex; flex-wrap: wrap; gap: 8px; justify-content: flex-end; max-width: 100%; }
.dgs-error {
  display: flex;
  align-items: center;
  gap: 8px;
  margin-top: 14px;
  padding: 9px 12px;
  border: 0.5px solid color-mix(in srgb, var(--dsw-alias-state-error-primary) 35%, transparent);
  border-radius: 10px;
  color: var(--dsw-alias-state-error-primary);
  background: color-mix(in srgb, var(--dsw-alias-state-error-primary) 8%, transparent);
  font-size: 12px;
  line-height: 18px;
}
.dgs-modalBackdrop {
  position: fixed;
  inset: 0;
  z-index: 1000;
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 24px;
  background: rgba(0, 0, 0, 0.42);
}
.dgs-modal {
  width: min(440px, 100%);
  padding: 20px;
  border: 0.5px solid var(--dsw-alias-border-l2);
  border-radius: 14px;
  background: var(--dsw-alias-bg-layer-1);
  color: var(--dsw-alias-label-primary);
  box-shadow: 0 16px 48px rgba(0, 0, 0, 0.35);
  outline: none;
}
.dgs-modalTitle { margin: 0 0 8px; font-size: 15px; line-height: 22px; font-weight: 600; }
.dgs-modalText { margin: 0; color: var(--dsw-alias-label-secondary); font-size: 13px; line-height: 20px; overflow-wrap: anywhere; }
.dgs-modalTarget { margin: 10px 0 0; color: var(--dsw-alias-label-primary); font-size: 13px; line-height: 20px; }
.dgs-modalActions { display: flex; justify-content: flex-end; gap: 8px; margin-top: 18px; }
.dgs-modalButton { height: 32px; padding: 0 14px; border: 0.5px solid var(--dsw-alias-border-l2); border-radius: 9px; background: transparent; color: var(--dsw-alias-label-primary); font: inherit; font-size: 13px; line-height: 30px; cursor: pointer; }
.dgs-modalButton:hover { border-color: var(--dsw-alias-brand-primary); color: var(--dsw-alias-brand-primary); }
.dgs-modalButton:focus-visible { outline: 2px solid var(--dsw-alias-brand-primary); outline-offset: 2px; }
.dgs-modalButton.is-primary { border-color: var(--dsw-alias-brand-primary); color: var(--dsw-alias-brand-primary); font-weight: 500; }
.dgs-modalButton:disabled { cursor: default; opacity: 0.55; }
.dgs-foot {
  margin: 16px 3px 0;
  color: var(--dsw-alias-label-secondary);
  font-size: 11.5px;
  line-height: 1.65;
  overflow-wrap: anywhere;
}
.dgs-loading {
  display: flex;
  align-items: center;
  justify-content: center;
  min-height: 148px;
  padding: 24px;
  border: 0.5px solid var(--dsw-alias-border-l1);
  border-radius: 14px;
  background: var(--dsw-alias-bg-layer-1);
  color: var(--dsw-alias-label-secondary);
  font-size: 12.5px;
}
@media (max-width: 620px) {
  .dgs-hero { align-items: flex-start; flex-wrap: wrap; padding: 14px; gap: 11px; }
  .dgs-status { margin-left: 55px; }
  .dgs-row { gap: 10px; }
  .dgs-control { width: 100%; justify-content: flex-start; }
  .dgs-input, .dgs-select, .dgs-pair { width: 100%; }
  .dgs-selectWrap { width: 100%; }
  .dgs-select { width: 100%; }
  .dgs-segmented { width: 100%; }
  .dgs-segment { flex: 1; padding: 0 6px; }
}
@media (prefers-reduced-motion: reduce) {
  .dgs-root *, .dgs-root *::before, .dgs-root *::after { transition: none !important; }
}
`

    let localeService = null
    let fallbackTranslate = (key) => key
    let desktopFilesRemote = null

    function useLocaleRevision() {
      const svc = localeService
      return useSyncExternalStore(
        useCallback((cb) => (svc && typeof svc.subscribe === 'function' ? svc.subscribe(cb) : () => {}), [svc]),
        useCallback(() => (svc && typeof svc.getSnapshot === 'function' ? svc.getSnapshot().revision : 0), [svc]),
        () => 0,
      )
    }

    function normalize(raw) {
      const input = raw && typeof raw === 'object' ? raw : {}
      return {
        enabled: typeof input.enabled === 'boolean' ? input.enabled : DEFAULTS.enabled,
        autoCapture: typeof input.autoCapture === 'boolean' ? input.autoCapture : DEFAULTS.autoCapture,
        hotkey: typeof input.hotkey === 'string' ? input.hotkey : DEFAULTS.hotkey,
        targetLanguage: TARGET_VALUES.includes(input.targetLanguage) ? input.targetLanguage : DEFAULTS.targetLanguage,
        appearance: APPEARANCE_VALUES.includes(input.appearance) ? input.appearance : DEFAULTS.appearance,
        showSource: typeof input.showSource === 'boolean' ? input.showSource : DEFAULTS.showSource,
        skipDSH: typeof input.skipDSH === 'boolean' ? input.skipDSH : DEFAULTS.skipDSH,
        screenshotEnabled: typeof input.screenshotEnabled === 'boolean' ? input.screenshotEnabled : DEFAULTS.screenshotEnabled,
        screenshotHotkey: typeof input.screenshotHotkey === 'string' ? input.screenshotHotkey : DEFAULTS.screenshotHotkey,
        screenshotAutoCopy: typeof input.screenshotAutoCopy === 'boolean' ? input.screenshotAutoCopy : DEFAULTS.screenshotAutoCopy,
        screenshotStrokeWidth: Number.isInteger(input.screenshotStrokeWidth) && input.screenshotStrokeWidth >= SCREENSHOT_STROKE_WIDTH_MIN && input.screenshotStrokeWidth <= SCREENSHOT_STROKE_WIDTH_MAX
          ? input.screenshotStrokeWidth
          : DEFAULTS.screenshotStrokeWidth,
        screenshotTextFontSize: Number.isInteger(input.screenshotTextFontSize) && input.screenshotTextFontSize >= SCREENSHOT_TEXT_FONT_SIZE_MIN && input.screenshotTextFontSize <= SCREENSHOT_TEXT_FONT_SIZE_MAX
          ? input.screenshotTextFontSize
          : DEFAULTS.screenshotTextFontSize,
        screenshotTextFontFamily: typeof input.screenshotTextFontFamily === 'string'
          ? (input.screenshotTextFontFamily.trim().slice(0,100) || DEFAULTS.screenshotTextFontFamily)
          : DEFAULTS.screenshotTextFontFamily,
        pinSaveDir: typeof input.pinSaveDir === 'string' ? input.pinSaveDir : DEFAULTS.pinSaveDir,
        pinHotkey: typeof input.pinHotkey === 'string' ? input.pinHotkey : DEFAULTS.pinHotkey,
        pinClickThroughHotkey: typeof input.pinClickThroughHotkey === 'string' ? input.pinClickThroughHotkey : DEFAULTS.pinClickThroughHotkey,
        pinHistoryRetention: PIN_HISTORY_RETENTION_VALUES.includes(input.pinHistoryRetention) ? input.pinHistoryRetention : DEFAULTS.pinHistoryRetention,
        provider: typeof input.provider === 'string' ? input.provider : '',
        model: typeof input.model === 'string' ? input.model : '',
        reasoningEffort: typeof input.reasoningEffort === 'string' ? input.reasoningEffort : '',
        translatePrompt: typeof input.translatePrompt === 'string' ? input.translatePrompt : '',
      }
    }

    function targetChoices(t) {
      return [
        { value: 'auto', label: t('targetAuto') },
        { value: 'zh', label: t('targetZh') },
        { value: 'en', label: t('targetEn') },
        { value: 'ja', label: t('targetJa') },
        { value: 'ko', label: t('targetKo') },
        { value: 'fr', label: t('targetFr') },
        { value: 'de', label: t('targetDe') },
        { value: 'es', label: t('targetEs') },
        { value: 'ru', label: t('targetRu') },
        { value: 'pt', label: t('targetPt') },
      ]
    }

    function appearanceChoices(t) {
      return [
        { value: 'dark', label: t('appearanceDark') },
        { value: 'light', label: t('appearanceLight') },
        { value: 'system', label: t('appearanceSystem') },
      ]
    }

    function pinHistoryRetentionChoices(t) {
      return [
        { value: '1d', label: t('pinHistoryRetention1d') },
        { value: '3d', label: t('pinHistoryRetention3d') },
        { value: '7d', label: t('pinHistoryRetention7d') },
        { value: '1m', label: t('pinHistoryRetention1m') },
        { value: 'forever', label: t('pinHistoryRetentionForever') },
      ]
    }

    const HOTKEY_MODIFIERS = new Set(['ctrl', 'control', 'alt', 'option', 'shift', 'win', 'windows', 'super', 'meta', 'cmd'])
    const HOTKEY_NAMED_KEYS = new Set([
      'space', 'enter', 'return', 'tab', 'esc', 'escape', 'backspace', 'delete', 'del', 'insert', 'ins',
      'home', 'end', 'pageup', 'pgup', 'pagedown', 'pgdn', 'up', 'down', 'left', 'right',
      'printscreen', 'prtsc', 'pause', 'capslock', 'minus', '-', 'equals', 'plus', '=', 'comma', ',',
      'period', '.', 'slash', '/', 'backtick', '`', 'semicolon', ';', 'quote', "'", 'bracketleft', '[',
      'bracketright', ']', 'backslash', '\\',
    ])

    /**
     * Mirror the native helper's chord grammar so an obvious typo is caught
     * before it is saved. Registration conflicts can only be detected by the
     * helper and are reported in the runtime log.
     */
    function hotkeySyntaxProblem(raw) {
      const spec = typeof raw === 'string' ? raw.trim() : ''
      if (spec.length === 0) return null
      const parts = spec.split('+').map((part) => part.trim()).filter(Boolean)
      let modifiers = 0
      let key = ''
      let hasKey = false
      for (const part of parts) {
        const low = part.toLowerCase()
        if (HOTKEY_MODIFIERS.has(low)) {
          modifiers += 1
          continue
        }
        if (hasKey) return 'multiple-keys'
        const isFunctionKey = /^f([1-9]|1[0-9]|2[0-4])$/.test(low)
        const isNamedKey = HOTKEY_NAMED_KEYS.has(low)
        const isLetterOrDigit = part.length === 1 && /^[a-z0-9]$/i.test(part)
        if (!isFunctionKey && !isNamedKey && !isLetterOrDigit) return `unknown-key:${part}`
        hasKey = true
        key = low
      }
      if (!hasKey) return 'no-key'
      if (modifiers === 0 && !/^f([1-9]|1[0-9]|2[0-4])$/.test(key)) return 'no-modifier'
      return null
    }

    function Svg({ size = 16, children, viewBox = '0 0 16 16', ...rest }) {
      return h('svg', {
        width: size,
        height: size,
        viewBox,
        fill: 'none',
        'aria-hidden': true,
        focusable: false,
        ...rest,
      }, children)
    }

    function SparkleMark() {
      return h('svg', {
        width: 29, height: 29, viewBox: '0 0 36 36', fill: 'none', 'aria-hidden': true, focusable: false,
      },
      h('defs', null,
        h('linearGradient', { id: 'dgs-hero-frame', x1: 5, y1: 10, x2: 27, y2: 29, gradientUnits: 'userSpaceOnUse' },
          h('stop', { stopColor: '#86B7FF' }), h('stop', { offset: 1, stopColor: '#5576FF' })),
        h('linearGradient', { id: 'dgs-hero-spark', x1: 24, y1: 4, x2: 32, y2: 13, gradientUnits: 'userSpaceOnUse' },
          h('stop', { stopColor: '#F6E8FF' }), h('stop', { offset: 0.55, stopColor: '#C4B5FD' }), h('stop', { offset: 1, stopColor: '#7C8CFF' })),
      ),
      h('rect', { x: 4.75, y: 10.75, width: 22.5, height: 18.5, rx: 5.25, fill: 'url(#dgs-hero-frame)', fillOpacity: 0.14, stroke: 'url(#dgs-hero-frame)', strokeWidth: 2 }),
      h('path', { d: 'M10.25 15.75H21.25M10.25 19.75H18.25M10.25 23.75H15.25', stroke: '#9CC5FF', strokeWidth: 2.25, strokeLinecap: 'round' }),
      h('path', { d: 'M27.7 3.8C28.2 6.8 29.2 7.8 32.2 8.3C29.2 8.8 28.2 9.8 27.7 12.8C27.2 9.8 26.2 8.8 23.2 8.3C26.2 7.8 27.2 6.8 27.7 3.8Z', fill: 'url(#dgs-hero-spark)' }),
      h('path', { d: 'M31.65 13.9C31.87 15.1 32.27 15.5 33.47 15.72C32.27 15.94 31.87 16.34 31.65 17.54C31.43 16.34 31.03 15.94 29.83 15.72C31.03 15.5 31.43 15.1 31.65 13.9Z', fill: '#B6A7FF' }))
    }

    function ChevronDown() {
      return h(Svg, { size: 12, viewBox: '0 0 12 12' },
        h('path', { d: 'M2.5 4.25L6 7.75L9.5 4.25', stroke: 'currentColor', strokeWidth: 1.5, strokeLinecap: 'round', strokeLinejoin: 'round' }))
    }

    function ChevronRight() {
      return h(Svg, { size: 13, viewBox: '0 0 14 14' },
        h('path', { d: 'M5 3L9 7L5 11', stroke: 'currentColor', strokeWidth: 1.5, strokeLinecap: 'round', strokeLinejoin: 'round' }))
    }

    function AlertIcon() {
      return h(Svg, { size: 15, viewBox: '0 0 16 16' },
        h('circle', { cx: 8, cy: 8, r: 6.25, stroke: 'currentColor', strokeWidth: 1.3 }),
        h('path', { d: 'M8 4.9V8.4', stroke: 'currentColor', strokeWidth: 1.4, strokeLinecap: 'round' }),
        h('circle', { cx: 8, cy: 10.8, r: 0.8, fill: 'currentColor' }))
    }

    function Switch({ label, hint, checked, onChange, disabled }) {
      return h('div', { className: 'dgs-row' },
        h('div', { className: 'dgs-rowText' },
          h('div', { className: 'dgs-label' }, label),
          hint ? h('div', { className: 'dgs-hint' }, hint) : null),
        h('div', { className: 'dgs-control' },
          h('button', {
            type: 'button',
            role: 'switch',
            className: 'dgs-switch',
            'aria-label': label,
            'aria-checked': checked,
            disabled: !!disabled,
            onClick: () => { if (!disabled) onChange(!checked) },
          }, h('span', { className: 'dgs-thumb' }))))
    }

    function SelectRow({ label, hint, value, options, onChange, disabled }) {
      return h('div', { className: 'dgs-row' },
        h('div', { className: 'dgs-rowText' },
          h('div', { className: 'dgs-label' }, label),
          hint ? h('div', { className: 'dgs-hint' }, hint) : null),
        h('div', { className: 'dgs-control' },
          h('div', { className: 'dgs-selectWrap' },
            h('select', {
              className: 'dgs-select',
              'aria-label': label,
              value,
              disabled: !!disabled,
              onChange: (event) => { onChange(event.target.value) },
            }, options.map((option) => h('option', { key: option.value, value: option.value }, option.label))),
            h('span', { className: 'dgs-chevron' }, h(ChevronDown)))))
    }

    function SegmentedRow({ label, hint, value, options, onChange, disabled }) {
      return h('div', { className: 'dgs-row' },
        h('div', { className: 'dgs-rowText' },
          h('div', { className: 'dgs-label' }, label),
          hint ? h('div', { className: 'dgs-hint' }, hint) : null),
        h('div', { className: 'dgs-control' },
          h('div', { className: 'dgs-segmented', role: 'group', 'aria-label': label },
            options.map((option) => h('button', {
              key: option.value,
              type: 'button',
              className: 'dgs-segment',
              'aria-pressed': value === option.value,
              disabled: !!disabled,
              onClick: () => { if (!disabled && value !== option.value) onChange(option.value) },
            }, option.label)))))
    }

    /**
     * Text field that keeps local draft state while focused and commits on
     * blur / Enter. Committing restarts the Host row, so the draft survives
     * until the accepted snapshot comes back.
     */
    function DraftRow({
      label, hint, value, placeholder, onCommit, disabled,
      multiline = false, maxLength = 200, inputClass = '', stacked = false,
      ariaLabel, actionLabel, actionBusy = false, onAction,
    }) {
      const [draft, setDraft] = useState(value)
      const focusedRef = useRef(false)
      const committingRef = useRef(false)
      const latestRef = useRef(value)
      latestRef.current = value

      useEffect(() => {
        if (!focusedRef.current) setDraft(value)
      }, [value])

      const commit = useCallback(async () => {
        if (committingRef.current) return
        if (draft === latestRef.current) return
        committingRef.current = true
        try {
          const ok = await onCommit(draft)
          if (!ok) setDraft(latestRef.current)
        } finally {
          committingRef.current = false
        }
      }, [draft, onCommit])

      const handleKeyDown = (event) => {
        if (event.key === 'Enter' && !event.nativeEvent?.isComposing) {
          if (!multiline || event.ctrlKey || event.metaKey) {
            event.preventDefault()
            void commit()
          }
        }
        if (event.key === 'Escape' && focusedRef.current) {
          setDraft(latestRef.current)
          event.currentTarget.blur()
        }
      }

      const commonProps = {
        'aria-label': ariaLabel || label,
        value: draft,
        placeholder,
        maxLength,
        disabled: !!disabled,
        spellCheck: false,
        onFocus: () => { focusedRef.current = true },
        onBlur: () => {
          focusedRef.current = false
          void commit()
        },
        onKeyDown: handleKeyDown,
        onChange: (event) => { setDraft(event.target.value) },
      }

      if (multiline) {
        return h('div', { className: `dgs-row is-stacked${stacked ? '' : ''}` },
          h('div', { className: 'dgs-rowText' },
            h('div', { className: 'dgs-label' }, label),
            hint ? h('div', { className: 'dgs-hint' }, hint) : null),
          h('div', { className: 'dgs-field' },
            h('textarea', { ...commonProps, className: 'dgs-textarea', rows: 4 })))
      }

      return h('div', { className: 'dgs-row' },
        h('div', { className: 'dgs-rowText' },
          h('div', { className: 'dgs-label' }, label),
          hint ? h('div', { className: 'dgs-hint' }, hint) : null),
        h('div', { className: 'dgs-control' },
          h('input', { ...commonProps, type: 'text', className: `dgs-input ${inputClass}` }),
          actionLabel ? h('button', {
            type: 'button',
            className: 'dgs-openDir',
            title: actionLabel,
            'aria-label': actionLabel,
            disabled: !!disabled || !!actionBusy,
            onMouseDown: (event) => { event.preventDefault() },
            onClick: () => { if (!disabled && !actionBusy && typeof onAction === 'function') onAction(draft) },
          }, actionLabel) : null))
    }

    function isAbsoluteWindowsPath(path) {
      return /^[A-Za-z]:[\\/]/.test(path) || path.startsWith('\\\\')
    }

    function ConfirmRetentionDialog({ t, targetLabel, onCancel, onConfirm }) {
      const dialogRef = useRef(null)
      useEffect(() => {
        const dialog = dialogRef.current
        const buttons = dialog ? Array.from(dialog.querySelectorAll('button:not(:disabled)')) : []
        const cancelButton = buttons[0] || dialog
        if (cancelButton && typeof cancelButton.focus === 'function') cancelButton.focus()
        const onKey = (event) => {
          if (event.key === 'Escape') {
            event.preventDefault(); event.stopPropagation(); onCancel()
            return
          }
          if (event.key !== 'Tab' || buttons.length === 0) return
          const index = buttons.indexOf(document.activeElement)
          if (event.shiftKey) {
            if (index <= 0) { event.preventDefault(); buttons[buttons.length - 1].focus() }
          } else if (index === buttons.length - 1 || index === -1) {
            event.preventDefault(); buttons[0].focus()
          }
        }
        document.addEventListener('keydown', onKey, true)
        return () => document.removeEventListener('keydown', onKey, true)
      }, [])
      return h('div', {
        className: 'dgs-modalBackdrop', role: 'presentation',
        onMouseDown: (event) => { if (event.target === event.currentTarget) onCancel() },
      }, h('div', {
        className: 'dgs-modal', role: 'dialog', 'aria-modal': 'true', tabIndex: -1, ref: dialogRef,
        'aria-labelledby': 'dgs-retention-confirm-title', 'aria-describedby': 'dgs-retention-confirm-desc',
      },
        h('h3', { id: 'dgs-retention-confirm-title', className: 'dgs-modalTitle' }, t('pinHistoryShortenTitle')),
        h('p', { id: 'dgs-retention-confirm-desc', className: 'dgs-modalText' }, t('pinHistoryShortenMessage')),
        h('p', { className: 'dgs-modalTarget' }, t('pinHistoryShortenTargetPrefix'), h('strong', null, targetLabel)),
        h('div', { className: 'dgs-modalActions' },
          h('button', { type: 'button', className: 'dgs-modalButton', onClick: onCancel }, t('pinHistoryShortenCancel')),
          h('button', { type: 'button', className: 'dgs-modalButton is-primary', onClick: onConfirm }, t('pinHistoryShortenConfirm')))))
    }

    function ConfigPage(props) {
      useLocaleRevision()
      const t = props.t || fallbackTranslate
      const form = props.configForm
      const [error, setError] = useState('')
      const [openingFolder, setOpeningFolder] = useState(false)
      const [retentionConfirm, setRetentionConfirm] = useState(null)
      const subscribe = useCallback((cb) => (form && typeof form.subscribe === 'function' ? form.subscribe(cb) : () => {}), [form])
      const getSnapshot = useCallback(() => (form && typeof form.getSnapshot === 'function'
        ? form.getSnapshot()
        : { status: 'loading', value: undefined, writable: false }), [form])
      const snapshot = useSyncExternalStore(subscribe, getSnapshot, getSnapshot)

      const setField = useCallback(async (field, value) => {
        if (!form) return false
        setError('')
        try {
          const accepted = await form.set(field, value)
          if (!accepted) {
            setError(t('saveFailed'))
            return false
          }
          return true
        } catch {
          setError(t('saveFailed'))
          return false
        }
      }, [form, t])

      if (props.view !== undefined && props.view !== 'page') return null
      if (!form) return null
      if (snapshot.status === 'loading' && snapshot.value === undefined) {
        return h('div', { className: 'dgs-root' },
          h('style', null, CSS),
          h('div', { className: 'dgs-loading', role: 'status' }, t('loading')))
      }
      if (snapshot.status === 'unavailable') {
        return h('div', { className: 'dgs-root' },
          h('style', null, CSS),
          h('div', { className: 'dgs-loading' }, t('unavailable')))
      }

      const value = normalize(snapshot.value)
      const readOnly = snapshot.writable === false
      const disabled = readOnly
      const targets = targetChoices(t)
      const appearances = appearanceChoices(t)
      const pinHistoryRetentions = pinHistoryRetentionChoices(t)
      const screenshotTextFontOptions = SCREENSHOT_TEXT_FONT_FAMILIES.includes(value.screenshotTextFontFamily)
        ? SCREENSHOT_TEXT_FONT_FAMILY_OPTIONS
        : [{ value: value.screenshotTextFontFamily, label: value.screenshotTextFontFamily }, ...SCREENSHOT_TEXT_FONT_FAMILY_OPTIONS]
      const pinSaveDirValue = (value.pinSaveDir || '').trim()
      const commitScreenshotStrokeWidth = (draft) => {
        const next = String(draft ?? '').trim()
        const px = /^\d+$/.test(next) ? Number(next) : NaN
        if (!Number.isInteger(px) || px < SCREENSHOT_STROKE_WIDTH_MIN || px > SCREENSHOT_STROKE_WIDTH_MAX) {
          setError(t('screenshotStrokeWidthInvalid'))
          return Promise.resolve(false)
        }
        return setField('screenshotStrokeWidth', px)
      }
      const commitScreenshotTextFontSize = (draft) => {
        const next = String(draft ?? '').trim()
        const px = /^\d+$/.test(next) ? Number(next) : NaN
        if (!Number.isInteger(px) || px < SCREENSHOT_TEXT_FONT_SIZE_MIN || px > SCREENSHOT_TEXT_FONT_SIZE_MAX) {
          setError(t('screenshotTextFontSizeInvalid'))
          return Promise.resolve(false)
        }
        return setField('screenshotTextFontSize', px)
      }
      const validatePinSaveDir = (draft) => {
        const next = String(draft ?? '').trim()
        if (!next) return { path: '', error: t('pinSaveDirEmpty') }
        if (!isAbsoluteWindowsPath(next)) return { path: '', error: t('pinSaveDirAbsolute') }
        return { path: next, error: '' }
      }
      const commitPinSaveDir = (draft) => {
        const checked = validatePinSaveDir(draft)
        if (checked.error) { setError(checked.error); return Promise.resolve(false) }
        return setField('pinSaveDir', checked.path)
      }
      const openPinSaveDir = async (draft) => {
        const checked = validatePinSaveDir(draft)
        if (checked.error) { setError(checked.error); return }
        setError('')
        setOpeningFolder(true)
        try {
          if (checked.path !== pinSaveDirValue) {
            const ok = await commitPinSaveDir(checked.path)
            if (!ok) return
            await new Promise((resolve) => setTimeout(resolve, 250))
          }
          if (!desktopFilesRemote) throw new Error('desktopFiles unavailable')
          const result = await desktopFilesRemote.open({ path: checked.path }, new AbortController().signal)
          if (!result || !result.ok) throw new Error('desktopFiles.open failed')
        } catch (_error) {
          setError(t('pinSaveDirOpenFailed'))
        } finally {
          setOpeningFolder(false)
        }
      }
      const changeRetention = (next) => {
        const nextIndex = PIN_HISTORY_RETENTION_VALUES.indexOf(next)
        const currentIndex = PIN_HISTORY_RETENTION_VALUES.indexOf(value.pinHistoryRetention)
        if (nextIndex >= 0 && currentIndex >= 0 && nextIndex < currentIndex) {
          setRetentionConfirm(next)
          return
        }
        void setField('pinHistoryRetention', next)
      }
      const confirmRetentionChange = () => {
        const next = retentionConfirm
        setRetentionConfirm(null)
        if (next !== null) void setField('pinHistoryRetention', next)
      }

      return h('div', { className: 'dgs-root', 'data-plugin': PACKAGE_NAME },
        h('style', null, CSS),
        h('div', { className: 'dgs-hero' },
          h('div', { className: 'dgs-heroIcon' }, h(SparkleMark)),
          h('div', { className: 'dgs-heroText' },
            h('div', { className: 'dgs-heroTitle' }, t('heroTitle')),
            h('div', { className: 'dgs-heroDesc' }, t('heroDesc'))),
          h('div', { className: `dgs-status${value.enabled ? ' is-on' : ''}`, role: 'status' },
            h('span', { className: 'dgs-statusDot' }),
            value.enabled ? t('heroOn') : t('heroOff'))),
        error ? h('div', { className: 'dgs-error', role: 'alert' }, h(AlertIcon), h('span', null, error)) : null,
        readOnly ? h('div', { className: 'dgs-error', role: 'status' }, h(AlertIcon), h('span', null, t('readOnly'))) : null,

        h('section', { className: 'dgs-group', 'aria-labelledby': 'dgs-selection-translation-title' },
          h('h3', { id: 'dgs-selection-translation-title', className: 'dgs-groupTitle' }, t('groupSelectionTranslation')),
          h('div', { className: 'dgs-card' },
            h(Switch, {
              label: t('enabledLabel'), hint: t('enabledHint'), checked: value.enabled, disabled,
              onChange: (next) => { void setField('enabled', next) },
            }),
            h(Switch, {
              label: t('autoCaptureLabel'), hint: t('autoCaptureHint'), checked: value.autoCapture, disabled,
              onChange: (next) => { void setField('autoCapture', next) },
            }),
            h(DraftRow, {
              label: t('hotkeyLabel'), hint: t('hotkeyHint'), value: value.hotkey,
              placeholder: t('hotkeyPlaceholder'), disabled,
              maxLength: 80, inputClass: 'is-short', ariaLabel: t('hotkeyLabel'),
              onCommit: (draft) => {
                const next = draft.trim()
                if (hotkeySyntaxProblem(next) !== null) {
                  setError(t('hotkeyInvalid'))
                  return Promise.resolve(false)
                }
                return setField('hotkey', next)
              },
            }),
            h(Switch, {
              label: t('skipDSHLabel'), hint: t('skipDSHHint'), checked: value.skipDSH, disabled,
              onChange: (next) => { void setField('skipDSH', next) },
            }),
            h(SelectRow, {
              label: t('targetLabel'), hint: t('targetHint'), value: value.targetLanguage,
              options: targets, disabled, onChange: (next) => { void setField('targetLanguage', next) },
            }),
            h(Switch, {
              label: t('showSourceLabel'), hint: t('showSourceHint'), checked: value.showSource, disabled,
              onChange: (next) => { void setField('showSource', next) },
            }),
            h(SegmentedRow, {
              label: t('appearanceLabel'), hint: t('appearanceHint'), value: value.appearance,
              options: appearances, disabled, onChange: (next) => { void setField('appearance', next) },
            })),

        h('details', { className: 'dgs-advanced' },
          h('summary', null,
            h('span', { className: 'dgs-advancedArrow' }, h(ChevronRight)),
            h('span', { className: 'dgs-advancedTitle' }, t('advancedTitle')),
            h('span', { className: 'dgs-advancedDesc' }, t('advancedDesc'))),
          h('div', { className: 'dgs-advancedBody' },
            h(DraftRow, {
              label: t('promptLabel'), hint: t('promptHint'), value: value.translatePrompt,
              placeholder: t('promptPlaceholder'), disabled, multiline: true,
              maxLength: MAX_PROMPT_LENGTH,
              onCommit: (draft) => setField('translatePrompt', draft),
            }),
            h('div', { className: 'dgs-row' },
              h('div', { className: 'dgs-rowText' },
                h('div', { className: 'dgs-label' }, t('providerLabel')),
                h('div', { className: 'dgs-hint' }, t('providerHint'))),
              h('div', { className: 'dgs-control' },
                h(DraftLike, {
                  value: value.provider, placeholder: t('providerPlaceholder'), disabled,
                  label: t('providerLabel'), maxLength: 160,
                  onCommit: (draft) => setField('provider', draft.trim()),
                }))),
            h('div', { className: 'dgs-row' },
              h('div', { className: 'dgs-rowText' },
                h('div', { className: 'dgs-label' }, t('modelLabel')),
                h('div', { className: 'dgs-hint' }, t('modelHint'))),
              h('div', { className: 'dgs-control' },
                h(DraftLike, {
                  value: value.model, placeholder: t('modelPlaceholder'), disabled,
                  label: t('modelLabel'), maxLength: 200, className: 'is-model',
                  onCommit: (draft) => setField('model', draft.trim()),
                })))))),

        h('section', { className: 'dgs-group', 'aria-labelledby': 'dgs-screenshot-title' },
          h('h3', { id: 'dgs-screenshot-title', className: 'dgs-groupTitle' }, t('groupScreenshot')),
          h('div', { className: 'dgs-card' },
            h(Switch, {
              label: t('screenshotEnabledLabel'), hint: t('screenshotEnabledHint'), checked: value.screenshotEnabled, disabled,
              onChange: (next) => { void setField('screenshotEnabled', next) },
            }),
            h(DraftRow, {
              label: t('screenshotHotkeyLabel'), hint: t('screenshotHotkeyHint'), value: value.screenshotHotkey,
              placeholder: t('screenshotHotkeyPlaceholder'), disabled,
              maxLength: 80, inputClass: 'is-short', ariaLabel: t('screenshotHotkeyLabel'),
              onCommit: (draft) => {
                const next = draft.trim()
                if (hotkeySyntaxProblem(next) !== null) {
                  setError(t('hotkeyInvalid'))
                  return Promise.resolve(false)
                }
                return setField('screenshotHotkey', next)
              },
            }),
            h(DraftRow, {
              label: t('pinHotkeyLabel'), hint: t('pinHotkeyHint'), value: value.pinHotkey,
              placeholder: t('pinHotkeyPlaceholder'), disabled,
              maxLength: 80, inputClass: 'is-short', ariaLabel: t('pinHotkeyLabel'),
              onCommit: (draft) => {
                const next = draft.trim()
                if (hotkeySyntaxProblem(next) !== null) {
                  setError(t('hotkeyInvalid'))
                  return Promise.resolve(false)
                }
                return setField('pinHotkey', next)
              },
            }),
            h(DraftRow, {
              label: t('pinClickThroughHotkeyLabel'), hint: t('pinClickThroughHotkeyHint'), value: value.pinClickThroughHotkey,
              placeholder: t('pinClickThroughHotkeyPlaceholder'), disabled,
              maxLength: 80, inputClass: 'is-short', ariaLabel: t('pinClickThroughHotkeyLabel'),
              onCommit: (draft) => {
                const next = draft.trim()
                if (hotkeySyntaxProblem(next) !== null) {
                  setError(t('hotkeyInvalid'))
                  return Promise.resolve(false)
                }
                return setField('pinClickThroughHotkey', next)
              },
            }),
            h(Switch, {
              label: t('screenshotAutoCopyLabel'), hint: t('screenshotAutoCopyHint'), checked: value.screenshotAutoCopy, disabled,
              onChange: (next) => { void setField('screenshotAutoCopy', next) },
            }),
            h(DraftRow, {
              label: t('screenshotStrokeWidthLabel'), hint: t('screenshotStrokeWidthHint'),
              value: String(value.screenshotStrokeWidth), placeholder: t('screenshotStrokeWidthPlaceholder'),
              disabled, maxLength: 3, inputClass: 'is-number', ariaLabel: t('screenshotStrokeWidthLabel'),
              onCommit: commitScreenshotStrokeWidth,
            }),
            h(DraftRow, {
              label: t('screenshotTextFontSizeLabel'), hint: t('screenshotTextFontSizeHint'),
              value: String(value.screenshotTextFontSize), placeholder: t('screenshotTextFontSizePlaceholder'),
              disabled, maxLength: 3, inputClass: 'is-number', ariaLabel: t('screenshotTextFontSizeLabel'),
              onCommit: commitScreenshotTextFontSize,
            }),
            h(SelectRow, {
              label: t('screenshotTextFontFamilyLabel'), hint: t('screenshotTextFontFamilyHint'),
              value: value.screenshotTextFontFamily, options: screenshotTextFontOptions, disabled,
              onChange: (next) => { void setField('screenshotTextFontFamily', next) },
            }),
            h(DraftRow, {
              label: t('pinSaveDirLabel'), hint: t('pinSaveDirHint'), value: value.pinSaveDir,
              placeholder: t('pinSaveDirPlaceholder'), disabled, maxLength: 500, inputClass: 'is-path',
              ariaLabel: t('pinSaveDirLabel'),
              onCommit: commitPinSaveDir,
              actionLabel: openingFolder ? t('pinSaveDirOpening') : t('pinSaveDirOpen'),
              actionBusy: openingFolder,
              onAction: (draft) => { void openPinSaveDir(draft) },
            }),
            h(SelectRow, {
              label: t('pinHistoryRetentionLabel'), hint: t('pinHistoryRetentionHint'), value: value.pinHistoryRetention,
              options: pinHistoryRetentions, disabled, onChange: changeRetention,
            }))),

        retentionConfirm !== null ? h(ConfirmRetentionDialog, {
          t,
          targetLabel: (pinHistoryRetentions.find((option) => option.value === retentionConfirm) || {}).label || retentionConfirm,
          onCancel: () => setRetentionConfirm(null),
          onConfirm: confirmRetentionChange,
        }) : null,
        h('div', { className: 'dgs-foot' }, t('footer')))
    }

    /**
     * Small controlled-input helper for provider/model rows whose row layout
     * is owned by the caller. Mirrors DraftRow's draft/commit semantics.
     */
    function DraftLike({ value, placeholder, disabled, label, maxLength, className = '', onCommit }) {
      const [draft, setDraft] = useState(value)
      const focusedRef = useRef(false)
      const latestRef = useRef(value)
      latestRef.current = value
      useEffect(() => {
        if (!focusedRef.current) setDraft(value)
      }, [value])
      const commit = () => {
        if (draft === latestRef.current) return
        void onCommit(draft)
      }
      return h('input', {
        type: 'text',
        className: `dgs-input ${className}`,
        'aria-label': label,
        value: draft,
        placeholder,
        maxLength,
        disabled: !!disabled,
        spellCheck: false,
        onFocus: () => { focusedRef.current = true },
        onBlur: () => { focusedRef.current = false; commit() },
        onKeyDown: (event) => {
          if (event.key === 'Enter' && !event.nativeEvent?.isComposing) {
            event.preventDefault()
            commit()
          }
          if (event.key === 'Escape' && focusedRef.current) {
            setDraft(latestRef.current)
            event.currentTarget.blur()
          }
        },
        onChange: (event) => { setDraft(event.target.value) },
      })
    }

    return {
      inject: ['slots', 'locale'],
      apply(ctx) {
        localeService = ctx.locale
        const dictionaries = { zh: ZH, en: EN }
        ctx.effect(() => ctx.locale.register(LOCALE_NS, dictionaries), 'dsh-global-selection: dictionaries')
        fallbackTranslate = ctx.locale.bind(LOCALE_NS)

        ctx.inject(['remote', 'remote.desktopFiles'], (scope) => {
          const remote = scope.remote.desktopFiles
          desktopFilesRemote = remote
          scope.effect(() => () => {
            if (desktopFilesRemote === remote) desktopFilesRemote = null
          }, 'dsh-global-selection: desktop files')
        })

        ctx.inject(['configForms', 'slots'], (scope) => {
          const form = scope.configForms.get(ROW_ID)
          scope.effect(
            () => scope.configForms.whileServed([ROW_ID], () => scope.slots.inject('plugins.bundle.config', () => scope.slots.register({
              name: 'plugins.bundle.config',
              key: PACKAGE_NAME,
              locale: LOCALE_NS,
              inject: () => ({ configForm: form }),
            }, ConfigPage))),
            'dsh-global-selection: settings page',
          )
        })
      },
    }
  },
})
